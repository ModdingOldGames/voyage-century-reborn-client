using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using OpenVCO.Protocol;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace OpenVCO.UI
{
    /// <summary>
    /// "Market Prices" (OpenVCO addition, not in 0.70; server docs/market-prices.md). Opened by the market button in the
    /// minimap frame's old auto-path slot (<see cref="MarketButton"/>). A search box with name suggestions ("MarketPrices
    /// Search text" -> "MarketItems"); for the chosen article ("MarketPrices Item key days" -> "MarketPrices ..."): the market
    /// price, the lowest sell and highest buy offer, the NPC shop's selling and buy-back prices and the bots' price cap, a
    /// chart over the last 24 hours / 7 days / 30 days (average traded price, the lows-to-highs band, the sell and buy offer
    /// lines, the NPC prices dashed, volume bars), the open offers and the latest trades. The chart reads out the point
    /// under the mouse. Refreshed every 30 s while open.
    /// </summary>
    public sealed class MarketPricesPanel : UiPanel, IUiInit
    {
        const float W = 600, H = 506;
        const float ChartX = 18, ChartY = 146, ChartW = 564, ChartH = 186;
        const int Supersample = 2;
        const float Refresh = 30f, SearchDelay = 0.3f;

        InputField _search;
        RectTransform _suggest;
        ScrollRect _suggestScroll;
        Text _name, _hover, _xLeft, _xMid, _xRight, _empty;
        readonly Text[] _info = new Text[9];
        readonly Text[] _yLabels = new Text[3];
        readonly Button[] _ranges = new Button[3];
        static readonly int[] RangeDays = { 1, 7, 30 };
        static readonly string[] RangeNames = { "24 hours", "7 days", "30 days" };
        RawImage _chart;
        Texture2D _tex;
        RectTransform _offers, _trades;
        string _item, _pendingSearch;
        int _days = 7;
        float _searchAt = -1f, _nextRefresh;
        bool _picking;

        sealed class Point { public long Start; public int Trades; public long Amount, Avg, Low, High, Ask, Bid; }
        long _price, _bestAsk, _bestBid, _npcSell, _npcBuy, _cap, _supply, _demand, _now, _step;
        bool _provision;
        int _trades24;
        /// <summary>The quality premium note (crafted bonus / wear markups, server "q" lines) shown under the legend while the
        /// mouse is off the chart; "" for articles without.</summary>
        string _qualityNote = "";
        readonly List<Point> _points = new List<Point>();
        float _lo, _hi;

        public void Init()
        {
            Ui.Script += (cmd, m) =>
            {
                if (cmd.Verb == "MarketPrices") OnChart(cmd.Raw);
                else if (cmd.Verb == "MarketItems") OnItems(cmd.Raw);
            };
        }

        /// <summary>Opens the window on an article.</summary>
        public void Open(string key)
        {
            Show();
            Select(key);
        }

        protected override VcoWindow Build()
        {
            var w = UiKit.Panel("marketPrices", "Market Prices", W, H);
            var t = w.transform;
            UiKit.Label(t, 18, 38, 40, 22, "Item:", 12, UiStyle.Caption, TextAnchor.MiddleLeft, "lblItem");
            _search = UiKit.Input(t, 58, 38, 250, 22, "", false, 40, "inSearch");
            w.Add("inSearch", (RectTransform)_search.transform);
            _search.onValueChanged.AddListener(v =>
            {
                if (_picking) return;
                _pendingSearch = (v ?? "").Trim();
                _searchAt = Time.unscaledTime + SearchDelay;
            });
            _search.onEndEdit.AddListener(v =>
            {
                // Enter takes the first suggestion
                var kb = UnityEngine.InputSystem.Keyboard.current;
                if (_suggest != null && _suggest.childCount > 0 && kb != null && (kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame)) PickFirst();
            });
            for (int i = 0; i < 3; i++)
            {
                int k = i;
                _ranges[i] = UiKit.Button(t, 382 + i * 68, 38, 65, 22, RangeNames[i], () => SetRange(RangeDays[k]), "btnRange" + RangeDays[i]);
                w.Add(_ranges[i].name, (RectTransform)_ranges[i].transform);
            }
            _name = UiKit.Label(t, 18, 66, W - 36, 20, "", 14, UiStyle.Gold, TextAnchor.MiddleLeft, "lblName");
            _name.fontStyle = FontStyle.Bold;
            for (int i = 0; i < _info.Length; i++)
                _info[i] = UiKit.Label(t, 18 + (i / 3) * 190, 90 + (i % 3) * 16, 188, 16, "", 12, UiStyle.Text, TextAnchor.MiddleLeft, "lblInfo" + i);
            // chart: one texture (drawn at twice the window's pixels so it stays sharp on large screens), labels over it
            var frame = UiKit.Image(t, "chartFrame", ChartX - 1, ChartY - 1, ChartW + 2, ChartH + 2, UiStyle.White, new Color32(97, 78, 43, 255));
            frame.raycastTarget = false;
            var chartRt = UiKit.Node(t, "chart", ChartX, ChartY, ChartW, ChartH);
            _chart = chartRt.gameObject.AddComponent<RawImage>();
            _chart.raycastTarget = true;
            _tex = new Texture2D((int)ChartW * Supersample, (int)ChartH * Supersample, TextureFormat.RGBA32, false) { name = "vco-market-chart", filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
            _chart.texture = _tex;
            for (int i = 0; i < 3; i++)
            {
                _yLabels[i] = UiKit.Label(chartRt, 4, 2 + i * ((ChartH * 0.70f) / 2f) - (i == 2 ? 14 : 0), 120, 14, "", 11, UiStyle.TextDim, TextAnchor.UpperLeft, "lblY" + i);
                _yLabels[i].raycastTarget = false;
            }
            _empty = UiKit.Label(chartRt, 0, ChartH / 2 - 10, ChartW, 20, "", 12, UiStyle.TextDim, TextAnchor.MiddleCenter, "lblEmpty");
            _empty.raycastTarget = false;
            _xLeft = UiKit.Label(t, ChartX, ChartY + ChartH + 2, 160, 14, "", 11, UiStyle.TextDim, TextAnchor.UpperLeft, "lblX0");
            _xMid = UiKit.Label(t, ChartX + ChartW / 2 - 80, ChartY + ChartH + 2, 160, 14, "", 11, UiStyle.TextDim, TextAnchor.UpperCenter, "lblX1");
            _xRight = UiKit.Label(t, ChartX + ChartW - 160, ChartY + ChartH + 2, 160, 14, "now", 11, UiStyle.TextDim, TextAnchor.UpperRight, "lblX2");
            var legend = UiKit.Label(t, ChartX, ChartY + ChartH + 17, ChartW, 15,
                string.Join("   ", new[]
                {
                    ("ffd26e", "— average traded"), ("e25a46", "— sell offers"), ("5ec25a", "— buy offers"),
                    ("7aa0e6", "- - NPC shop price"), ("969696", "- - NPC buy-back"), ("8c7450", "█ volume"),
                }.Select(p => "<color=#" + p.Item1 + ">" + Core.Loc.Tr(p.Item2) + "</color>")),
                11, UiStyle.TextDim, TextAnchor.MiddleCenter, "lblLegend");
            legend.raycastTarget = false;
            _hover = UiKit.Label(t, ChartX, ChartY + ChartH + 33, ChartW, 15, "", 11, UiStyle.Text, TextAnchor.MiddleCenter, "lblHover");
            UiKit.Label(t, 18, 384, 276, 16, "Open offers", 12, UiStyle.Gold, TextAnchor.MiddleLeft, "lblOffers").fontStyle = FontStyle.Bold;
            UiKit.Label(t, 306, 384, 276, 16, "Latest trades", 12, UiStyle.Gold, TextAnchor.MiddleLeft, "lblTrades").fontStyle = FontStyle.Bold;
            _offers = UiKit.ScrollList(t, 18, 402, 276, 92, out _, "offers", true);
            _trades = UiKit.ScrollList(t, 306, 402, 276, 92, out _, "trades", true);
            // suggestions drop down over the window under the search box
            _suggest = UiKit.ScrollList(t, 58, 61, 250, 8 * 18 + 6, out _suggestScroll, "suggestions", true);
            var holder = (RectTransform)_suggestScroll.transform;
            var back = holder.GetComponent<Image>();
            if (back != null) back.color = new Color(0.07f, 0.06f, 0.05f, 0.97f);
            holder.gameObject.SetActive(false);
            Draw();
            ShowRange();
            return w;
        }

        protected override void OnShow()
        {
            _nextRefresh = 0f;
            if (_item == null)
            {
                _name.text = "";
                _empty.text = "Type an item name above to see its market prices.";
            }
        }

        public override void Tick()
        {
            if (Window == null) return;
            if (_searchAt > 0f && Time.unscaledTime >= _searchAt)
            {
                _searchAt = -1f;
                if (string.IsNullOrEmpty(_pendingSearch)) HideSuggestions();
                else Client?.Command("MarketPrices Search " + _pendingSearch);
            }
            if (_item != null && Time.unscaledTime >= _nextRefresh) Ask();
            Hover();
        }

        void Ask()
        {
            _nextRefresh = Time.unscaledTime + Refresh;
            if (_item != null) Client?.Command("MarketPrices Item " + _item + " " + _days.ToString(CultureInfo.InvariantCulture));
        }

        void SetRange(int days)
        {
            _days = days;
            ShowRange();
            Ask();
        }

        void ShowRange()
        {
            for (int i = 0; i < 3; i++)
            {
                var label = _ranges[i] != null ? _ranges[i].GetComponentInChildren<Text>() : null;
                if (label == null) continue;
                bool on = RangeDays[i] == _days;
                label.color = on ? Color.white : (Color)UiStyle.Caption;
                label.fontStyle = on ? FontStyle.Bold : FontStyle.Normal;
            }
            _xLeft.text = RangeNames[Array.IndexOf(RangeDays, _days)] + " ago";
            _xMid.text = _days == 1 ? "12 hours ago" : _days == 7 ? "3.5 days ago" : "15 days ago";
        }

        void Select(string key)
        {
            if (string.IsNullOrEmpty(key)) return;
            _item = key;
            HideSuggestions();
            _picking = true;
            if (_search != null) _search.text = UiText.Get(key);
            _picking = false;
            Ask();
        }

        void PickFirst()
        {
            var row = _suggest.childCount > 0 ? _suggest.GetChild(0).GetComponent<Button>() : null;
            if (row != null) row.onClick.Invoke();
        }

        void HideSuggestions()
        {
            if (_suggestScroll != null) _suggestScroll.gameObject.SetActive(false);
        }

        // ---- replies --------------------------------------------------------------------------------------------------

        void OnItems(string raw)
        {
            if (Window == null || !IsOpen) return;
            var w = raw.Split(new[] { ' ', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            UiKit.Clear(_suggest);
            int shown = 0;
            for (int i = 2; i + 1 < w.Length; i += 2)
            {
                string key = ScriptText.Untoken(w[i]), name = UiText.Get(key);
                if (string.IsNullOrEmpty(name) || name == key) name = ScriptText.Untoken(w[i + 1]);
                UiKit.Row(_suggest, name, () => Select(key), UiStyle.Text, 12, 18);
                shown++;
            }
            if (shown == 0) UiKit.Row(_suggest, "No article of that name.", null, UiStyle.TextDim, 12, 18);
            _suggestScroll.gameObject.SetActive(true);
            _suggestScroll.transform.SetAsLastSibling();
        }

        static long L(string[] w, int i) => i < w.Length && long.TryParse(w[i], NumberStyles.Integer, CultureInfo.InvariantCulture, out long v) ? v : 0;

        void OnChart(string raw)
        {
            if (Window == null) return;
            var lines = raw.Split('\n');
            var head = lines[0].Split(' ');
            if (head.Length < 6 || head[1] != _item) return;
            string serverName = ScriptText.Untoken(head[2]);
            _step = L(head, 4);
            _now = L(head, 5);
            _points.Clear();
            var offers = new List<string[]>();
            var trades = new List<string[]>();
            var quality = new List<string>();
            string learned = "";
            foreach (string line in lines)
            {
                var w = line.Split(' ');
                switch (w[0])
                {
                    case "m":
                        _price = L(w, 1); _bestAsk = L(w, 2); _bestBid = L(w, 3); _npcSell = L(w, 4); _npcBuy = L(w, 5); _cap = L(w, 6);
                        _supply = L(w, 7); _demand = L(w, 8); _provision = L(w, 9) != 0; _trades24 = (int)L(w, 10);
                        break;
                    case "p":
                        _points.Add(new Point { Start = L(w, 1), Trades = (int)L(w, 2), Amount = L(w, 3), Avg = L(w, 4), Low = L(w, 5), High = L(w, 6), Ask = L(w, 7), Bid = L(w, 8) });
                        break;
                    case "o": offers.Add(w); break;
                    case "t": trades.Add(w); break;
                    case "q":
                    {
                        long mk = L(w, 2);
                        quality.Add(TipText.Quality(ScriptText.Untoken(w.Length > 1 ? w[1] : "").Replace("Fine work, ", "")) + " <color=#ffff00>" + (mk >= 0 ? "+" : "-") +
                                    UiText.Money(Math.Abs(mk)) + "</color>");
                        break;
                    }
                    case "Q":
                        if (L(w, 2) > 0) learned = " (learned from " + L(w, 2) + " sale" + (L(w, 2) == 1 ? "" : "s") + ")";
                        break;
                }
            }
            string name = UiText.Get(_item);
            _name.text = string.IsNullOrEmpty(name) || name == _item ? serverName : name;
            MarketQuotes.Put(_item, _price, _trades24, true);
            string Money(long v) => v > 0 ? "<color=#ffff00>" + UiText.Money(v) + "</color>" : "<color=#a09680>-</color>";
            _info[0].text = "Market price: " + Money(_price);
            _info[1].text = "Traded (24 h): " + _trades24.ToString(CultureInfo.InvariantCulture) + (_trades24 == 1 ? " sale" : " sales");
            _info[2].text = "On offer / wanted: " + _supply.ToString(CultureInfo.InvariantCulture) + " / " + _demand.ToString(CultureInfo.InvariantCulture);
            _info[3].text = "Lowest sell offer: " + Money(_bestAsk);
            _info[4].text = "Highest buy offer: " + Money(_bestBid);
            _info[5].text = _provision ? "<color=#f0a050>Provision: bots never sell it</color>" : "";
            _qualityNote = quality.Count > 0 ? "Quality premium" + learned + ":  " + string.Join("   ", quality) : "";
            _info[6].text = "NPC shop sells for: " + (_npcSell > 0 ? Money(_npcSell) : "<color=#a09680>not sold</color>");
            _info[7].text = "NPC shop buys for: " + Money(_npcBuy);
            _info[8].text = "Bots ask at most: " + (_cap > 0 ? Money(_cap) : "<color=#a09680>no cap</color>");
            UiKit.Clear(_offers);
            offers.Sort((a, b) => a[1] == b[1] ? L(a, 2).CompareTo(L(b, 2)) : string.CompareOrdinal(b[1], a[1]));
            foreach (var o in offers)
            {
                bool selling = o[1] == "S";
                string who = ScriptText.Untoken(o.Length > 4 ? o[4] : ""), place = ScriptText.Untoken(o.Length > 5 ? o[5] : "");
                UiKit.Row(_offers, "<color=" + (selling ? "#e25a46" : "#5ec25a") + ">" + string.Format(Core.Loc.Tr(selling ? "Sells {0} at {1}" : "Buys {0} at {1}"), L(o, 3), "</color><color=#ffff00>" + UiText.Money(L(o, 2))) + "</color>  " +
                    "<color=#a09680>" + who + ", " + place + "</color>", null, UiStyle.Text, 11, 15);
            }
            if (offers.Count == 0) UiKit.Row(_offers, "Nobody offers or asks for it now.", null, UiStyle.TextDim, 11, 15);
            UiKit.Clear(_trades);
            for (int i = trades.Count - 1; i >= 0; i--)
            {
                var tr = trades[i];
                // a crafted / worn copy: what it really sold for and its quality (the chart has its plain-copy price)
                long paid = L(tr, 8);
                string q = paid > 0 && tr.Length > 9 ? ScriptText.Untoken(tr[9]) : "";
                string at = paid > 0 ? UiText.Money(paid) + "</color> <color=#c8b88a>(" + q + ")" : UiText.Money(L(tr, 2));
                UiKit.Row(_trades, Ago(_now - L(tr, 1)) + ": " + L(tr, 3) + " at <color=#ffff00>" + at + "</color>  " +
                    "<color=#a09680>" + ScriptText.Untoken(tr.Length > 4 ? tr[4] : "") + ", " + ScriptText.Untoken(tr.Length > 5 ? tr[5] : "") + "</color>", null, UiStyle.Text, 11, 15);
            }
            if (trades.Count == 0) UiKit.Row(_trades, "No trades recorded yet.", null, UiStyle.TextDim, 11, 15);
            Draw();
        }

        static string Ago(long seconds)
        {
            if (seconds < 90) return "just now";
            if (seconds < 5400) return (seconds / 60) + " min ago";
            if (seconds < 129600) return (seconds / 3600) + " h ago";
            return (seconds / 86400) + " days ago";
        }

        // ---- chart ----------------------------------------------------------------------------------------------------

        static readonly Color32 Back = new Color32(16, 14, 11, 235), Grid = new Color32(58, 50, 38, 255), Volume = new Color32(140, 116, 80, 200),
            Band = new Color32(255, 210, 110, 46), AvgColor = new Color32(255, 210, 110, 255), AskColor = new Color32(226, 90, 70, 255),
            BidColor = new Color32(94, 194, 90, 255), NpcSellColor = new Color32(122, 160, 230, 255), NpcBuyColor = new Color32(150, 150, 150, 255);
        Color32[] _px;
        int _tw, _th;

        /// <summary>Price area: the top 70 % of the chart; volume bars: the bottom 24 %.</summary>
        float PriceY(double v) => (float)(_th * 0.30 + (v - _lo) / Math.Max(1e-6, _hi - _lo) * _th * 0.66);

        void Draw()
        {
            if (_tex == null) return;
            _tw = _tex.width; _th = _tex.height;
            if (_px == null || _px.Length != _tw * _th) _px = new Color32[_tw * _th];
            for (int i = 0; i < _px.Length; i++) _px[i] = Back;
            int n = _points.Count;
            var values = new List<double>();
            foreach (var p in _points)
            {
                if (p.Trades > 0) { values.Add(p.Low); values.Add(p.High); values.Add(p.Avg); }
                if (p.Ask > 0) values.Add(p.Ask);
                if (p.Bid > 0) values.Add(p.Bid);
            }
            if (_price > 0) values.Add(_price);
            bool any = n > 0 && values.Count > 0;
            if (_empty != null) _empty.text = _item == null ? _empty.text : any ? "" : "No trades or offers in this period.";
            if (any)
            {
                double lo = double.MaxValue, hi = double.MinValue;
                foreach (double v in values) { lo = Math.Min(lo, v); hi = Math.Max(hi, v); }
                // the NPC prices join the scale when they are near the market (not to flatten the line)
                if (_npcBuy > 0 && _npcBuy >= lo * 0.6) lo = Math.Min(lo, _npcBuy);
                if (_npcSell > 0 && _npcSell <= hi * 1.6) hi = Math.Max(hi, _npcSell);
                if (_cap > 0 && _cap <= hi * 1.3) hi = Math.Max(hi, _cap);
                double pad = Math.Max(1, (hi - lo) * 0.08);
                _lo = (float)Math.Max(0, lo - pad);
                _hi = (float)(hi + pad);
            }
            else { _lo = 0; _hi = 1; }
            // grid
            for (int g = 0; g <= 2; g++) HLine(Mathf.RoundToInt(PriceY(_lo + (_hi - _lo) * g / 2.0)), Grid, 0);
            HLine(Mathf.RoundToInt(_th * 0.26f), Grid, 0);
            if (any)
            {
                float slot = _tw / (float)n;
                long most = 1;
                foreach (var p in _points) most = Math.Max(most, p.Amount);
                for (int i = 0; i < n; i++)
                {
                    var p = _points[i];
                    int x0 = Mathf.RoundToInt(i * slot + slot * 0.18f), x1 = Mathf.Max(x0 + 1, Mathf.RoundToInt((i + 1) * slot - slot * 0.18f));
                    if (p.Amount > 0) Rect(x0, 2, x1, 2 + Mathf.Max(2, Mathf.RoundToInt(p.Amount / (float)most * _th * 0.22f)), Volume);
                    if (p.Trades > 0 && p.High > p.Low) Rect(x0, Mathf.RoundToInt(PriceY(p.Low)), x1, Mathf.RoundToInt(PriceY(p.High)), Band);
                }
                if (_npcBuy > 0 && _npcBuy >= _lo && _npcBuy <= _hi) HLine(Mathf.RoundToInt(PriceY(_npcBuy)), NpcBuyColor, 10);
                if (_npcSell > 0 && _npcSell >= _lo && _npcSell <= _hi) HLine(Mathf.RoundToInt(PriceY(_npcSell)), NpcSellColor, 10);
                Series(p => p.Ask, AskColor, slot, 2);
                Series(p => p.Bid, BidColor, slot, 2);
                Series(p => p.Trades > 0 ? p.Avg : 0, AvgColor, slot, 3);
            }
            _tex.SetPixels32(_px);
            _tex.Apply(false);
            if (_yLabels[0] != null)
            {
                _yLabels[0].text = any ? UiText.Money((long)Math.Round(_hi)) : "";
                _yLabels[1].text = any ? UiText.Money((long)Math.Round((_hi + _lo) / 2)) : "";
                _yLabels[2].text = any ? UiText.Money((long)Math.Round(_lo)) : "";
                // the labels sit on the grid lines (chart pixels = texture pixels / Supersample, y down)
                for (int g = 0; g < 3; g++)
                {
                    double v = g == 0 ? _hi : g == 1 ? (_hi + _lo) / 2 : _lo;
                    float y = ChartH - PriceY(v) / Supersample;
                    ((RectTransform)_yLabels[g].transform).anchoredPosition = new Vector2(4, -(y - (g == 0 ? -1 : 13)));
                }
            }
        }

        void Series(Func<Point, long> value, Color32 color, float slot, int thick)
        {
            int px = -1, py = -1;
            for (int i = 0; i < _points.Count; i++)
            {
                long v = value(_points[i]);
                if (v <= 0) continue;
                int x = Mathf.RoundToInt((i + 0.5f) * slot), y = Mathf.RoundToInt(PriceY(v));
                if (px >= 0) Line(px, py, x, y, color, thick);
                Dot(x, y, color, thick + 1);
                px = x; py = y;
            }
        }

        void Put(int x, int y, Color32 c)
        {
            if (x < 0 || y < 0 || x >= _tw || y >= _th) return;
            int i = y * _tw + x;
            if (c.a == 255) { _px[i] = c; return; }
            var b = _px[i];
            float a = c.a / 255f;
            _px[i] = new Color32((byte)(b.r + (c.r - b.r) * a), (byte)(b.g + (c.g - b.g) * a), (byte)(b.b + (c.b - b.b) * a), 255);
        }

        void Rect(int x0, int y0, int x1, int y1, Color32 c)
        {
            if (y1 < y0) { int t = y0; y0 = y1; y1 = t; }
            for (int y = y0; y <= y1; y++) for (int x = x0; x < x1; x++) Put(x, y, c);
        }

        void HLine(int y, Color32 c, int dash)
        {
            for (int x = 0; x < _tw; x++)
                if (dash == 0 || (x / dash) % 2 == 0) { Put(x, y, c); Put(x, y + 1, c); }
        }

        void Dot(int cx, int cy, Color32 c, int r)
        {
            for (int y = -r; y <= r; y++) for (int x = -r; x <= r; x++) if (x * x + y * y <= r * r) Put(cx + x, cy + y, c);
        }

        void Line(int x0, int y0, int x1, int y1, Color32 c, int thick)
        {
            int steps = Mathf.Max(Mathf.Abs(x1 - x0), Mathf.Abs(y1 - y0));
            int half = thick / 2;
            for (int s = 0; s <= steps; s++)
            {
                float f = steps == 0 ? 0 : s / (float)steps;
                int x = Mathf.RoundToInt(Mathf.Lerp(x0, x1, f)), y = Mathf.RoundToInt(Mathf.Lerp(y0, y1, f));
                for (int dy = -half; dy <= half; dy++) for (int dx = -half; dx <= half; dx++) Put(x + dx, y + dy, c);
            }
        }

        /// <summary>Reads out the point under the mouse.</summary>
        void Hover()
        {
            if (_chart == null || _hover == null) return;
            var mouse = UnityEngine.InputSystem.Mouse.current;
            if (mouse == null || _points.Count == 0) { _hover.text = ""; return; }
            var rt = _chart.rectTransform;
            var canvas = _chart.canvas;
            var cam = canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay ? canvas.worldCamera : null;
            if (!RectTransformUtility.RectangleContainsScreenPoint(rt, mouse.position.ReadValue(), cam))
            {
                _hover.text = _qualityNote.Length > 0 ? _qualityNote : "Point at the chart for the figures of an hour or day.";
                return;
            }
            RectTransformUtility.ScreenPointToLocalPointInRectangle(rt, mouse.position.ReadValue(), cam, out var local);
            float fx = (local.x - rt.rect.xMin) / rt.rect.width;
            int i = Mathf.Clamp(Mathf.FloorToInt(fx * _points.Count), 0, _points.Count - 1);
            var p = _points[i];
            string when = Ago(_now - p.Start - _step) + (_step >= 86400 ? " (a day)" : _step >= 21600 ? " (6 h)" : " (an hour)");
            if (_now - p.Start <= _step) when = "this " + (_step >= 86400 ? "day" : _step >= 21600 ? "6 h" : "hour");
            string Money(long v) => v > 0 ? UiText.Money(v) : "-";
            _hover.text = when + ":  " + (p.Trades > 0
                ? "average <color=#ffd26e>" + Money(p.Avg) + "</color> (" + Money(p.Low) + " - " + Money(p.High) + "), " + p.Trades + " sales, " + p.Amount + " pcs"
                : "no sales") + ";  sell offers <color=#e25a46>" + Money(p.Ask) + "</color>, buy offers <color=#5ec25a>" + Money(p.Bid) + "</color>";
        }
    }

    /// <summary>
    /// The Market Prices button in the minimap frame's auto-path slot (0.70 hud.xml dlgMap C3DButton at 138,27 with the
    /// autopath_normal / _into / _down art, which no 0.70 draw.ini defines). The coin stack uses the same slot and hit area in all three states.
    /// </summary>
    public static class MarketButton
    {
        static Sprite[] _art;

        public static Button Create(RectTransform slot, Transform parent, float size, Action onClick)
        {
            var art = Art();
            var rt = UiKit.Node(parent, "btnMarketPrices", 0, 0, size, size);
            if (slot != null)
            {
                rt.anchorMin = slot.anchorMin;
                rt.anchorMax = slot.anchorMax;
                rt.pivot = slot.pivot;
                rt.anchoredPosition = slot.anchoredPosition;
                rt.SetSiblingIndex(slot.GetSiblingIndex());
            }
            var img = UiKit.Paint(rt.gameObject, art[0], Color.white, true);
            img.type = Image.Type.Simple;
            var button = rt.gameObject.AddComponent<Button>();
            button.targetGraphic = img;
            button.transition = Selectable.Transition.SpriteSwap;
            button.spriteState = new SpriteState { highlightedSprite = art[1], pressedSprite = art[2], selectedSprite = art[0], disabledSprite = art[0] };
            var nav = button.navigation;
            nav.mode = Navigation.Mode.None;
            button.navigation = nav;
            button.onClick.AddListener(() => Audio.VcoAudio.Click("SE3018"));
            if (onClick != null) button.onClick.AddListener(() => onClick());
            UiTooltip.Attach(img, () => "<color=" + UiTooltip.Yellow + ">Market Prices</color>");
            return button;
        }

        // MarketCoins is a horizontal strip of square normal, hover and pressed frames.
        static Sprite[] Art()
        {
            if (_art != null && _art[0] != null) return _art;
            var sheet = Resources.Load<Texture2D>("MarketCoins");
            int side = sheet.height;
            _art = new Sprite[3];
            for (int i = 0; i < _art.Length; i++)
                _art[i] = Sprite.Create(sheet, new Rect(i * side, 0, side, side),
                    new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect);
            return _art;
        }
    }
}

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using OpenVCO.Client;
using OpenVCO.Core;
using UnityEngine;
using UnityEngine.UI;

namespace OpenVCO.UI
{
    /// <summary>
    /// Bags and ship chests that add slots for good (server ClientSession.BagSpace). The server says what each of them does
    /// for this character: "SlotUnlocks bag bagMax ship shipMax key,kind,size,slots,state ..." (state ok / used / max /
    /// away), at login, on every scene and after every unlock. Every tip of such an article, in whatever window, carries a
    /// marker line under its name (<see cref="Mark"/>); <see cref="UiTooltip"/> expands it when it draws the tip, so it is
    /// always about the character who looks and changes as soon as the server says so. Nothing is worked out here.
    /// </summary>
    public static class SlotUnlocks
    {
        /// <summary>Start of the marker line: Marker + article key.</summary>
        public const char Marker = '\u0006';
        /// <summary>Start of the "right-click" line: HintMarker + article key; shown only while the article can be used.</summary>
        public const char HintMarker = '\u0010';
        /// <summary>First character of the large state line: with the green check mark, with the red cross.</summary>
        public const char Good = '\u000e', Bad = '\u000f';
        public const string GoodColor = "#3cf03c", BadColor = "#ff4a3a", Dim = "#b2ad8a";

        public sealed class Entry
        {
            public string Key, Kind, State;
            public int Size, Slots;
            public bool Chest => Kind == "chest";
        }

        static readonly List<Entry> Entries = new List<Entry>();

        public static int Bag { get; private set; }
        public static int BagMax { get; private set; }
        public static int Ship { get; private set; }
        public static int ShipMax { get; private set; }
        /// <summary>The server moves articles within a page of the bag or ship (its line ends in "moves"; servers up to rc11
        /// do not, and there an article clicked onto another cell of its page goes back as before).</summary>
        public static bool Moves { get; private set; }
        /// <summary>The server lets articles be put on the ground (its line has the word "drops"; servers up to rc12 do not).</summary>
        public static bool Drops { get; private set; }
        /// <summary>Changes with every report of the server (an open tip redraws).</summary>
        public static int Version { get; private set; }

        /// <summary>Reads a SlotUnlocks line; false when it is not one.</summary>
        public static bool Read(ScriptCommand cmd)
        {
            if (cmd.Verb != "SlotUnlocks") return false;
            Bag = cmd.Int(0);
            BagMax = cmd.Int(1);
            Ship = cmd.Int(2);
            ShipMax = cmd.Int(3);
            Moves = Array.IndexOf(cmd.Words, "moves") >= 0;
            Drops = Array.IndexOf(cmd.Words, "drops") >= 0;
            Entries.Clear();
            for (int i = 4; i < cmd.Words.Length; i++)
            {
                string[] p = cmd.Words[i].Split(',');
                if (p.Length < 5) continue;
                int.TryParse(p[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out int size);
                int.TryParse(p[3], NumberStyles.Integer, CultureInfo.InvariantCulture, out int slots);
                Entries.Add(new Entry { Key = p[0], Kind = p[1], Size = size, Slots = slots, State = p[4] });
            }
            Version++;
            ItemSlot.RefreshUnusableAll();
            return true;
        }

        public static Entry Of(string key)
        {
            if (!string.IsNullOrEmpty(key))
                foreach (var e in Entries) if (e.Key == key) return e;
            return null;
        }

        public static Entry Of(IDictionary<string, object> item) => item == null ? null : Of(UiText.Str(item, "Name"));

        /// <summary>True when this character cannot use the bag or chest now (the red square).</summary>
        public static bool Unusable(IDictionary<string, object> item) => Of(item) is Entry e && e.State != "ok";

        /// <summary>An item tip with the marker line under the name; other articles pass unchanged.</summary>
        public static string Mark(string tooltip, IDictionary<string, object> item)
        {
            if (string.IsNullOrEmpty(tooltip) || Of(item) is not Entry e) return tooltip;
            int end = tooltip.IndexOf('\n');
            string line = "\n" + UiTooltip.Left + Marker + e.Key;
            return end < 0 ? tooltip + line : tooltip.Insert(end, line);
        }

        /// <summary>The "right-click" line of a bag or ship chest: gone while this character cannot use it.</summary>
        public static string Hint(Entry e) => "\n" + HintMarker + e.Key;

        /// <summary>Replaces the marker line by the state for this character. <paramref name="icons"/>: the large line keeps its
        /// check mark / cross character, which the tooltip draws as a picture; without it the text stands alone.</summary>
        public static string Expand(string text, bool icons = true)
        {
            if (string.IsNullOrEmpty(text) || text.IndexOf(Marker) < 0 && text.IndexOf(HintMarker) < 0) return text;
            var sb = new StringBuilder(text.Length + 200);
            foreach (string line in text.Split('\n'))
            {
                int m = line.IndexOf(Marker), h = line.IndexOf(HintMarker);
                if (h >= 0)
                {
                    if (Of(line.Substring(h + 1).Trim()) is Entry hinted && hinted.State == "ok") sb.Append(TipText.Hint(Loc.Tr("Right-click to use it")));
                    continue;
                }
                string shown = m < 0 ? line : Of(line.Substring(m + 1).Trim()) is Entry e ? Lines(e, icons) : null;
                if (shown == null) continue;
                if (sb.Length > 0) sb.Append('\n');
                sb.Append(shown);
            }
            return sb.ToString();
        }

        static string Colored(string color, string text) => "<color=" + color + ">" + text + "</color>";

        /// <summary>The state in one or two words, translated.</summary>
        public static string Headline(Entry e)
            => Caps(e.State == "ok" ? Loc.Tr("Can be used") : e.State == "used" ? Loc.Tr("Already used") : e.State == "away" ? Loc.Tr("Cannot be used here") : Loc.Tr("Cannot be used"));

        static string Caps(string text) => (Loc.Language == "tr" ? text.Replace('i', 'İ').Replace('ı', 'I') : text).ToUpperInvariant();

        /// <summary>What using it does, or why it cannot be used, translated.</summary>
        public static string Reason(Entry e)
        {
            string name = UiText.Get(e.Key);
            int now = e.Chest ? Ship : Bag, max = e.Chest ? ShipMax : BagMax, then = Mathf.Min(max, now + e.Slots);
            switch (e.State)
            {
                case "ok":
                    return e.Chest ? Loc.Tr($"Adds {e.Slots} slots to your ship's Article page ({now} -> {then}), for good.")
                        : Loc.Tr($"Adds {e.Slots} slots to every bag tab ({now} -> {then}), for good.");
                case "used": return Loc.Tr($"This character cannot use another {name}. You can still sell or trade it.");
                case "away": return Loc.Tr("Your ship is out of reach: use the chest in a port or at sea.");
                default: return e.Chest ? Loc.Tr($"Your ship's Article page already has all {max} slots.") : Loc.Tr($"Your bag already has all {max} slots in every tab.");
            }
        }

        static string Lines(Entry e, bool icons)
        {
            bool ok = e.State == "ok";
            string color = ok ? GoodColor : BadColor;
            var sb = new StringBuilder();
            sb.Append(icons ? (ok ? Good : Bad).ToString() : UiTooltip.Left).Append(Colored(color, "<b>" + Headline(e) + "</b>"));
            sb.Append('\n').Append(UiTooltip.Left).Append(Colored(color, Reason(e)));
            foreach (var other in Entries)
            {
                if (other.Kind != e.Kind) continue;
                bool used = other.State == "used";
                sb.Append('\n').Append(UiTooltip.Left).Append(used ? Colored(Dim, Loc.Tr($"{UiText.Get(other.Key)}: used")) : Loc.Tr($"{UiText.Get(other.Key)}: not used yet"));
            }
            sb.Append('\n').Append(UiTooltip.Left).Append(Colored(UiTooltip.Yellow, Total(e.Chest)));
            return sb.ToString();
        }

        static string Total(bool chest) => chest ? Loc.Tr($"Ship Article page: {Ship} of {ShipMax} slots") : Loc.Tr($"Bag slots: {Bag} of {BagMax} per tab");

        /// <summary>Tip of a locked cell: how to open more.</summary>
        public static string LockedTip(bool ship)
        {
            string title = Colored(UiTooltip.Yellow, Loc.Tr("Locked slot"));
            if (ship)
                return UiTooltip.Left + title + "\n" + UiTooltip.Left + Loc.Tr("Ship chests open 6 slots each on this page: Small, Medium and Large, one of each. Shipbuilders make them; you can also buy them from other players.")
                    + (ShipMax > 0 ? "\n" + UiTooltip.Left + Colored(UiTooltip.Yellow, Total(true)) : "");
            return UiTooltip.Left + title + "\n" + UiTooltip.Left + Loc.Tr("Each of these opens 2 more slots in every bag tab:")
                + "\n" + UiTooltip.Left + Loc.Tr("- profession level 30, 60, 90 and 120")
                + "\n" + UiTooltip.Left + Loc.Tr("- a Small, a Medium and a Large Bag, made by tailors")
                + "\n" + UiTooltip.Left + Loc.Tr("- two rewards of the long quest chains")
                + (BagMax > 0 ? "\n" + UiTooltip.Left + Colored(UiTooltip.Yellow, Total(false)) : "");
        }

        // ---- pictures ---------------------------------------------------------------------------------------------------

        static Sprite _check, _cross;

        /// <summary>The red cross in the lower left corner of a picture while the bag or chest on it cannot be used: the red square
        /// alone hardly shows on orange and brown pictures. The other corners hold the amount, the key and "0 sold".</summary>
        public static void Badge(Transform cell, ref Image badge, IDictionary<string, object> item)
        {
            bool on = Unusable(item);
            if (badge == null)
            {
                if (!on) return;
                var rt = UiKit.Stretch(cell, "cannot-use", 1, 1, 1, 1);
                rt.anchorMin = rt.anchorMax = rt.pivot = Vector2.zero;
                rt.sizeDelta = new Vector2(15, 15);
                rt.anchoredPosition = new Vector2(1, 1);
                badge = UiKit.Paint(rt.gameObject, UiStyle.Circle, new Color(0.08f, 0.02f, 0.02f, 0.92f));
                badge.raycastTarget = false;
                var cross = UiKit.Stretch(rt, "cross", 2, 2, 2, 2);
                UiKit.Paint(cross.gameObject, Symbol(false), Color.white).raycastTarget = false;
            }
            badge.gameObject.SetActive(on);
        }

        /// <summary>The check mark or the cross, drawn here: the game's faces have neither in every language.</summary>
        public static Sprite Symbol(bool ok) => ok ? _check != null ? _check : _check = Draw(true) : _cross != null ? _cross : _cross = Draw(false);

        static Sprite Draw(bool ok)
        {
            const int n = 48;
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { name = ok ? "vco-check" : "vco-cross", wrapMode = TextureWrapMode.Clamp };
            Vector2[] line = ok ? new[] { new Vector2(8, 24), new Vector2(19, 12), new Vector2(19, 12), new Vector2(40, 38) }
                : new[] { new Vector2(10, 10), new Vector2(38, 38), new Vector2(10, 38), new Vector2(38, 10) };
            Color32 color = ok ? new Color32(0x3c, 0xf0, 0x3c, 255) : new Color32(0xff, 0x4a, 0x3a, 255);
            var px = new Color32[n * n];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    var p = new Vector2(x + 0.5f, y + 0.5f);
                    float d = Mathf.Min(Distance(p, line[0], line[1]), Distance(p, line[2], line[3]));
                    color.a = (byte)(255 * Mathf.Clamp01(5.5f - d));
                    px[y * n + x] = color;
                }
            tex.SetPixels32(px);
            tex.Apply(false, true);
            return Sprite.Create(tex, new Rect(0, 0, n, n), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect);
        }

        static float Distance(Vector2 p, Vector2 a, Vector2 b)
        {
            Vector2 ab = b - a;
            return (p - a - ab * Mathf.Clamp01(Vector2.Dot(p - a, ab) / ab.sqrMagnitude)).magnitude;
        }
    }

    /// <summary>A cell that was just unlocked glows gold for a moment.</summary>
    public sealed class SlotGlow : MonoBehaviour
    {
        const float Seconds = 3f;
        Image _image;
        float _until;

        public static void Show(ItemSlot cell)
        {
            var glow = cell.GetComponentInChildren<SlotGlow>(true);
            if (glow == null)
            {
                var rt = UiKit.Stretch(cell.transform, "unlocked", 0, 0, 0, 0);
                glow = rt.gameObject.AddComponent<SlotGlow>();
                glow._image = UiKit.Paint(rt.gameObject, UiStyle.White, Color.clear);
                glow._image.raycastTarget = false;
            }
            glow._until = Time.unscaledTime + Seconds;
            glow.gameObject.SetActive(true);
        }

        void Update()
        {
            float left = _until - Time.unscaledTime;
            if (left <= 0) { gameObject.SetActive(false); return; }
            _image.color = new Color(1f, 0.85f, 0.35f, 0.6f * Mathf.Min(1f, left / Seconds * 2f) * (0.6f + 0.4f * Mathf.Sin(Time.unscaledTime * 9f)));
        }
    }
}

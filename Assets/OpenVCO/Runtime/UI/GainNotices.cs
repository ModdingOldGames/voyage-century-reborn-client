using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;
using UnityEngine;
using UnityEngine.UI;

namespace OpenVCO.UI
{
    /// <summary>
    /// The 0.70 notice box of the HUD (wn_3dwnd dialogbox4.cpp, control.ini [Other_00000808] "system information window"):
    /// the 297 x 56 frame part11.tga 0,451-297,507 (draw.ini Other_00000808), centred (CenterX) 144 px above the bottom edge
    /// (by = 144: top 568 at 768, as DlgSystemMessage.xml and the beta 1.21 capture 80-audit3/21-gather-1 show), a 32 x 32
    /// picture at 5,11 (Photo, Other_00000809) and the text in its ScrollBox at 48,7 (Other_00000807, 345 x 40). The kinds of
    /// window/systeminfo.ini [info] (2, 3, 5, 7, 54) are shown in it, in their [color] with their [config] prefix; the picture
    /// is [image] &lt;kind&gt;.image / .rect when the kind has one (Information, Upgrade, Prompt), for a sale (7)
    /// the silver icon, and for an article gain (5) the article's own picture, found in the client's item views by the bracketed name of the server line
    /// ("You receive 2 [Crab Pincers]."; Bounty Bay Online 1.9 shows the same box with the item there).
    /// Timing from the same sections: the box hides delaytime 3000 ms after its line has scrolled in, lines scroll by
    /// ScrollStep 3 px per ScrollTime 10 ms and the scroll box fades a line over fade_delaytime 300 ms ([ScorllBox]).
    /// The original keeps one box and scrolls each new line into it (no merging of repeated articles). OpenVCO shows one
    /// box per line instead: the newest at the original place, the older ones pushed up at the scroll speed, each fading
    /// out on its own 3 s after it arrived.
    /// </summary>
    public sealed class GainNotices
    {
        // The server uses systeminfo.ini's second [Gain] slot for a sale receipt.
        public const int SaleKind = 7;

        const float Width = 297f, Height = 56f, Bottom = 144f;
        /// <summary>Distance between stacked boxes: the frame height plus a 2 px gap (OpenVCO; the original has one box).</summary>
        const float Pitch = 58f;
        const float Delay = 3f;     // control.ini [Other_00000808] delaytime = 3000
        const float Fade = 0.3f;    // control.ini [ScorllBox] fade_delaytime = 300
        const float Speed = 300f;   // ScrollStep 3 px every ScrollTime 10 ms
        const int MaxShown = 5;

        sealed class Notice
        {
            public RectTransform Root;
            public CanvasGroup Group;
            public float Born, Y, Until;
        }

        readonly RectTransform _layer;
        readonly List<Notice> _live = new List<Notice>();   // newest first

        public GainNotices(Transform hud)
        {
            _layer = UiKit.Stretch(hud, "noticeBox");
            var canvas = _layer.gameObject.AddComponent<Canvas>();
            canvas.overrideSorting = true;
            canvas.sortingOrder = 490;
        }

        /// <summary>Shows one line of a systeminfo.ini [info] kind; <paramref name="text"/> is the server text without prefix.</summary>
        public void Push(int kind, string prefix, string text, Color32 colour)
        {
            if (_layer == null || string.IsNullOrEmpty(text)) return;
            // "[Upgrade] Your skill reached level 2." (capture 80-audit3/21-gather-1): the prefix, a space, the line
            Show(Picture(kind, text), string.IsNullOrEmpty(prefix) ? text : prefix + " " + text, colour, Delay);
        }

        /// <summary>Shows a box with its own picture for its own time (an achievement, OpenVCO).</summary>
        public void Show(Sprite pic, string line, Color32 colour, float seconds)
        {
            if (_layer == null) return;
            var root = UiKit.Node(_layer, "notice", 0, 0, Width, Height);
            root.anchorMin = root.anchorMax = new Vector2(0.5f, 0f);
            root.pivot = new Vector2(0.5f, 0f);
            var frame = VcoUi.Sprites.Sub("part11", 0, 451, 297, 507);
            var back = UiKit.Image(root, "frame", 0, 0, Width, Height, frame, frame != null ? Color.white : new Color(0.05f, 0.07f, 0.12f, 0.85f));
            back.type = Image.Type.Simple;
            if (pic != null)
            {
                var photo = UiKit.Image(root, "photo", 5, 11, 32, 32, pic);
                photo.type = Image.Type.Simple;
                photo.preserveAspect = true;
            }
            var label = UiKit.Label(root, 48, 7, Width - 48 - 6, 40, line, 12, colour, TextAnchor.MiddleLeft, "text", true);
            label.supportRichText = false;
            label.verticalOverflow = VerticalWrapMode.Truncate;
            label.raycastTarget = false;
            var group = root.gameObject.AddComponent<CanvasGroup>();
            group.alpha = 0f;
            group.blocksRaycasts = false;
            group.interactable = false;
            float now = Time.unscaledTime;
            // the new line scrolls in from below the box's place
            var n = new Notice { Root = root, Group = group, Born = now, Y = Bottom - Height * 0.5f, Until = now + seconds };
            root.anchoredPosition = new Vector2(0f, n.Y);
            _live.Insert(0, n);
            for (int i = MaxShown; i < _live.Count; i++) _live[i].Until = Mathf.Min(_live[i].Until, now);
        }

        /// <summary>The part of the screen's width (0..1) in whose middle the boxes stand.</summary>
        public void Between(float left, float right)
        {
            if (_layer == null) return;
            _layer.anchorMin = new Vector2(left, 0f);
            _layer.anchorMax = new Vector2(right, 1f);
        }

        public void Tick()
        {
            float now = Time.unscaledTime, dt = Time.unscaledDeltaTime;
            for (int i = 0; i < _live.Count; i++)
            {
                var n = _live[i];
                if (n.Root == null) { _live.RemoveAt(i--); continue; }
                float target = Bottom + i * Pitch;
                n.Y = Mathf.MoveTowards(n.Y, target, Speed * Mathf.Max(dt, 0f));
                n.Root.anchoredPosition = new Vector2(0f, n.Y);
                float alpha = Mathf.Clamp01((now - n.Born) / Fade);
                if (now > n.Until) alpha = Mathf.Min(alpha, 1f - (now - n.Until) / Fade);
                if (alpha <= 0f && now > n.Until)
                {
                    UnityEngine.Object.Destroy(n.Root.gameObject);
                    _live.RemoveAt(i--);
                    continue;
                }
                n.Group.alpha = alpha;
            }
        }

        /// <summary>Removes every box (scene change, leaving the HUD).</summary>
        public void Clear()
        {
            foreach (var n in _live) if (n.Root != null) UnityEngine.Object.Destroy(n.Root.gameObject);
            _live.Clear();
        }

        // ---- picture ------------------------------------------------------------------------------------------------

        static readonly Regex Bracketed = new Regex(@"\[([^\[\]]+)\]", RegexOptions.Compiled);
        static readonly Regex Counted = new Regex(@"\d+\s*x\s+(.+?)\.?\s*$", RegexOptions.Compiled);

        /// <summary>The line's picture; the Information one of systeminfo.ini when it has none (a bounty paid, a pet tamed): the
        /// frame's picture square is never empty.</summary>
        static Sprite Picture(int kind, string text) => OwnPicture(kind, text) ?? KindImage(2);

        static Sprite OwnPicture(int kind, string text)
        {
            if (kind == SaleKind) return VcoUi.Sprites.Sub("part003", 119, 80, 142, 105); // HUD silver icon
            var image = KindImage(kind);
            if (image != null) return image;
            if (kind != 5) return null;
            // the server sends the line in the player's language: the article's English name finds its picture
            string name = ArticleName(OpenVCO.Core.Loc.ToEnglish(text));
            return string.IsNullOrEmpty(name) ? null : ItemPicture(OpenVCO.Core.Loc.English(name));
        }

        /// <summary>The article named by a gain line: the last [bracketed] name, else "n x Name".</summary>
        public static string ArticleName(string text)
        {
            if (string.IsNullOrEmpty(text)) return null;
            var all = Bracketed.Matches(text);
            if (all.Count > 0) return all[all.Count - 1].Groups[1].Value.Trim();
            var m = Counted.Match(text);
            return m.Success ? m.Groups[1].Value.Trim() : null;
        }

        /// <summary>The picture of an article the client holds in any item view (bag, hold, spoils), by display name.</summary>
        static Sprite ItemPicture(string name)
        {
            var c = UiData.Client;
            if (c == null) return null;
            foreach (var view in c.World.Views.Values)
            {
                if (view == null) continue;
                foreach (var item in view.Items.Values)
                {
                    if (!string.Equals(UiText.ItemName(item)?.Trim(), name, StringComparison.OrdinalIgnoreCase)) continue;
                    var s = UiData.ItemIcon(item);
                    if (s != null) return s;
                }
            }
            return null;
        }

        /// <summary>systeminfo.ini [image] &lt;kind&gt;.image ("interface\part11.tga") cut at &lt;kind&gt;.rect.</summary>
        static Sprite KindImage(int kind)
        {
            var section = UiText.IniOf("systeminfo.ini")?.GetSection("image");
            if (section == null) return null;
            string k = kind.ToString(CultureInfo.InvariantCulture);
            string file = section.Get(k + ".image")?.Trim();
            string rect = section.Get(k + ".rect")?.Trim();
            if (string.IsNullOrEmpty(file) || string.IsNullOrEmpty(rect)) return null;
            var p = rect.Split(',');
            if (p.Length < 4) return null;
            int[] v = new int[4];
            for (int i = 0; i < 4; i++) if (!int.TryParse(p[i].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out v[i])) return null;
            string tex = file.Replace('\\', '/');
            int slash = tex.LastIndexOf('/');
            if (slash >= 0) tex = tex.Substring(slash + 1);
            int dot = tex.LastIndexOf('.');
            if (dot > 0) tex = tex.Substring(0, dot);
            return VcoUi.Sprites.Sub(tex, v[0], v[1], v[2], v[3]);
        }
    }
}

using System;
using System.Collections.Generic;
using OpenVCO.Formats.Ini;
using UnityEngine;
using UnityEngine.UI;

namespace OpenVCO.UI
{
    /// <summary>One entry of the 0.70 discovery catalogue (ini/window/finding_animal/conch/nature/plant/relic.ini).</summary>
    public sealed class FindingEntry
    {
        public string Catalogue;   // "finding_animal" ...
        public int Section;        // the [N] section
        public string NameKey;     // IDName key of the name
        public string Name;
        public string Intro;
        public int Grade;
        public string Image;       // 64 x 64 picture (TEXTURES/interface/finding/23xxxx.bmp): HUD-free logbook tile
        public string ImageView;   // 256 x 256 picture (15xxxx.bmp): the card

        /// <summary>The category word of the card's title row (formatstring.ini finding_info1 "0Level12").</summary>
        public string Category => FindingCatalog.CategoryName(Catalogue);
    }

    /// <summary>
    /// The discovery catalogue read from the install's finding_*.ini (name key, intro, grade, image, imageview), by
    /// (catalogue, section) for the server's "Found" line and by name key for the logbook's task_finding rows. Nine entries lack both picture sizes in 0.70.
    /// Only their artwork is substituted, keeping the discovery and its proof tied to the original entry.
    /// </summary>
    public static class FindingCatalog
    {
        public static readonly string[] Catalogues = { "finding_nature", "finding_animal", "finding_plant", "finding_relic", "finding_conch" };

        static Dictionary<string, FindingEntry> _byKey;
        static Dictionary<string, FindingEntry> _bySection;
        static List<FindingEntry> _all;

        public static IReadOnlyList<FindingEntry> All { get { Load(); return _all; } }

        public static FindingEntry Find(string catalogue, int section)
        {
            Load();
            return _bySection.TryGetValue(catalogue.ToLowerInvariant() + "#" + section, out var e) ? e : null;
        }

        public static FindingEntry ByKey(string nameKey)
        {
            Load();
            return nameKey != null && _byKey.TryGetValue(nameKey, out var e) ? e : null;
        }

        /// <summary>The category word: control.ini names the notice icons Other_00000447 动物 animal, 446 植物 plant,
        /// 445 遗迹 relic, 448 自然 nature and IDName00013027 (namelist "Shells").</summary>
        public static string CategoryName(string catalogue)
        {
            switch (catalogue)
            {
                case "finding_animal": return "Animal";
                case "finding_plant": return "Plant";
                case "finding_relic": return "Relic";
                case "finding_nature": return "Nature";
                case "finding_conch":
                    string shells = UiText.Get("IDName00013027");
                    return string.IsNullOrEmpty(shells) || shells == "IDName00013027" ? "Shells" : shells;
                default: return "";
            }
        }

        /// <summary>control.ini section of the category's blinking notice icon (wn_3dwnd "Found" handler [RE]).</summary>
        public static string NoticeSection(string catalogue)
        {
            switch (catalogue)
            {
                case "finding_animal": return "Other_00000402_Other_00000447";
                case "finding_plant": return "Other_00000402_Other_00000446";
                case "finding_relic": return "Other_00000402_Other_00000445";
                case "finding_nature": return "Other_00000402_Other_00000448";
                default: return "Other_00000402_IDName00013027";
            }
        }

        public static Sprite Picture(FindingEntry entry, bool thumbnail)
        {
            if (entry == null) return null;
            // Prefer either original size, including pictures restored by a different install or a mod.
            var own = PicturePair(entry.Image, entry.ImageView, thumbnail);
            if (own != null) return own;

            // 0.70 duplicates these subjects under other sections. Use the catalogue paths for
            // both sizes, without redirecting Find/ByKey or recursing through missing pictures.
            int alternate;
            switch (entry.Catalogue, entry.Section)
            {
                case ("finding_plant", 903): alternate = 270; break; // Olive (Olea europaea)
                case ("finding_plant", 911):
                    // Castor-oil Plant has no duplicate. Unlisted lobed foliage is a visual stand-in.
                    return PicturePair("interface/finding/233754.bmp", "interface/finding/153754.bmp", thumbnail);
                case ("finding_animal", 458): alternate = 418; break; // Salmon,Trout (trout portrait)
                case ("finding_relic", 60): alternate = 903; break; // Pyramid
                case ("finding_relic", 62): alternate = 908; break; // Stonehenge
                case ("finding_relic", 65): alternate = 912; break; // Hanging Gardens
                case ("finding_relic", 69): alternate = 904; break; // Blue Mosque
                case ("finding_relic", 91): alternate = 913; break; // Borobudur
                case ("finding_relic", 109): alternate = 911; break; // Taj Mahal
                default: return null;
            }
            var other = Find(entry.Catalogue, alternate);
            return other == null ? null : PicturePair(other.Image, other.ImageView, thumbnail);
        }

        /// <summary>True for an item picture number that names a 64 x 64 picture of this catalogue.</summary>
        public static bool IsPicture(int photo) => photo >= 231000 && photo < 236000;

        static readonly Dictionary<int, Sprite> _thumbnails = new Dictionary<int, Sprite>();

        /// <summary>The bag picture of a discovered article, from the player's install. Where this install lacks it: the entry's
        /// large picture or stand-in, else what these articles showed before, the basket for a plant and the book for the rest.</summary>
        public static Sprite Thumbnail(int photo)
        {
            if (_thumbnails.TryGetValue(photo, out var known) && known != null) return known;
            string file = "interface/finding/" + photo + ".bmp";
            var pic = Picture(file);
            if (pic == null)
            {
                Load();
                pic = Picture(_all.Find(e => e.Image != null && e.Image.EndsWith(photo + ".bmp", StringComparison.OrdinalIgnoreCase)), true);
                if (pic == null) pic = VcoUi.Sprites.Icon(photo / 1000 == 233 ? 170116 : 140803);
                Debug.LogWarning("[OpenVCO.UI] discovery picture TEXTURES/" + file + " is missing: " + (pic != null ? pic.name : "nothing") + " is shown instead");
            }
            _thumbnails[photo] = pic;
            return pic;
        }

        static Sprite PicturePair(string tile, string card, bool thumbnail)
        {
            var pic = Picture(thumbnail ? tile : card);
            return pic != null ? pic : Picture(thumbnail ? card : tile);
        }

        /// <summary>A whole picture named by an ini value such as "interface\\finding\\152001.bmp".</summary>
        public static Sprite Picture(string iniPath)
        {
            if (string.IsNullOrEmpty(iniPath)) return null;
            string p = iniPath.Replace('\\', '/').Replace("//", "/").Trim();
            return VcoUi.Sprites.File("TEXTURES/" + p);
        }

        static void Load()
        {
            if (_all != null) return;
            _all = new List<FindingEntry>();
            _byKey = new Dictionary<string, FindingEntry>(StringComparer.OrdinalIgnoreCase);
            _bySection = new Dictionary<string, FindingEntry>(StringComparer.OrdinalIgnoreCase);
            foreach (string catalogue in Catalogues)
            {
                IniFile ini = UiText.IniOf(catalogue + ".ini");
                if (ini == null) continue;
                foreach (var s in ini.Sections)
                {
                    if (!int.TryParse(s.Name, out int section)) continue;
                    string key = s.Get("name")?.Trim();
                    if (string.IsNullOrEmpty(key)) continue;
                    var e = new FindingEntry
                    {
                        Catalogue = catalogue,
                        Section = section,
                        NameKey = key,
                        Name = UiText.Get(key),
                        Intro = (s.Get("intro") ?? "").Replace('\u0003', ' ').Trim(),
                        Grade = s.GetInt("grade", 1),
                        Image = s.Get("image")?.Trim(),
                        ImageView = s.Get("imageview")?.Trim(),
                    };
                    _all.Add(e);
                    _byKey[key] = e;
                    _bySection[catalogue + "#" + section] = e;
                }
            }
        }
    }

    /// <summary>
    /// The discovery card dlgFinding (UI/main/dlg/DlgFinding.xml, 296 x 435 at 364, 166; frame Other_00000251_Other_00000276):
    /// imgFinding 258 x 258 at (19, 29) shows the entry's 256 x 256 imageview, labFindingName the title row from
    /// formatstring.ini finding_info1 "${0}Level${1}${2}" (name, grade, category; the BBO 1.9 capture shows it as
    /// "Bellwether   Level1   Animal"), mlbFindingIntro (MultiListBox/Finding, viewrect 5,5,235,75, a scroll bar at 236)
    /// the intro text [RE of UILogic_Main 0.70 dlgFinding, behaviour only]. btnQuit closes it.
    /// </summary>
    public sealed class FindingPanel : UiPanel
    {
        const float Line = 15;
        static readonly Color Ink = new Color32(58, 34, 14, 255);
        FindingEntry _entry;
        readonly List<Text> _rows = new List<Text>();
        readonly List<string> _lines = new List<string>();
        int _top;
        float _width = 230;

        public FindingEntry Entry => _entry;

        public void Show(FindingEntry entry)
        {
            if (entry == null) return;
            _entry = entry;
            _top = 0;
            Show();
        }

        protected override VcoWindow Build()
        {
            var w = OpenXml("dlgFinding", 364, 166);
            if (w == null) w = UiKit.Panel("dlgFinding", "Discovery", 296, 435, 364, 166);
            var t = w.transform;
            var list = t.Find("mlbFindingIntro") as RectTransform;
            if (list == null) list = UiKit.Node(t, "mlbFindingIntro", 22, 320, 252, 85);
            _width = 230;
            for (int i = 0; i < 5; i++)
            {
                var label = UiKit.Label(list, 5, 5 + i * Line, _width, Line, "", 12, Ink, TextAnchor.UpperLeft, "line" + i);
                label.raycastTarget = false;
                _rows.Add(label);
            }
            Interact.Click(list, "scrollbar/btn_sub", () => { _top = Mathf.Max(0, _top - 1); ShowLines(); });
            Interact.Click(list, "scrollbar/btn_add", () => { _top = Mathf.Max(0, Mathf.Min(_top + 1, _lines.Count - _rows.Count)); ShowLines(); });
            return w;
        }

        public override void Refresh()
        {
            if (Window == null || _entry == null) return;
            var t = Window.transform;
            var img = t.Find("imgFinding");
            if (img != null)
            {
                var pic = FindingCatalog.Picture(_entry, thumbnail: false);
                var image = img.GetComponent<Image>() ?? img.gameObject.AddComponent<Image>();
                image.sprite = pic != null ? pic : UiStyle.White;
                image.color = pic != null ? Color.white : new Color(0, 0, 0, 0.6f);
                image.preserveAspect = false;
                image.raycastTarget = false;
                image.type = Image.Type.Simple;
                // the 256 x 256 picture in the 258 x 258 box (one pixel of frame each side)
                var rt = (RectTransform)img;
                if (rt.sizeDelta.x < 2) rt.sizeDelta = new Vector2(258, 258);
            }
            var name = t.Find("labFindingName");
            if (name != null)
            {
                var label = name.GetComponentInChildren<Text>(true) ?? Interact.Caption(name, "", new Color32(77, 29, 0, 255));
                label.alignment = TextAnchor.UpperCenter;
                label.horizontalOverflow = HorizontalWrapMode.Overflow;
                label.text = Title(_entry);
                // DlgFinding.xml: left 70, showwidth 275, tamode 1 (centred): centre the row over the picture
                var rt = (RectTransform)name;
                rt.anchoredPosition = new Vector2(19, rt.anchoredPosition.y);
                rt.sizeDelta = new Vector2(258, Mathf.Max(16, rt.sizeDelta.y));
            }
            _lines.Clear();
            var font = _rows.Count > 0 ? _rows[0].font : null;
            var findings = UiData.Table("task_finding");
            if (findings != null && findings.ColumnIndex("Authenticated") >= 0)
            {
                foreach (var row in findings.Rows)
                {
                    if (!string.Equals(UiData.Cell(row, findings, "Name"), _entry.NameKey, StringComparison.OrdinalIgnoreCase)) continue;
                    bool identified = UiData.CellInt(row, findings, "Authenticated") != 0;
                    _lines.Add(identified ? "Authenticated" : "Not authenticated");
                    if (!identified)
                    {
                        _lines.Add("Take the record to an identifier");
                        _lines.Add("such as Pascal in Athens City.");
                    }
                    break;
                }
            }
            foreach (string l in VcoFonts.CharWrap(_entry.Intro ?? "", font, Mathf.FloorToInt(_width)).Split('\n')) _lines.Add(l);
            var bar = t.Find("mlbFindingIntro/scrollbar");
            if (bar != null) bar.gameObject.SetActive(_lines.Count > _rows.Count);
            ShowLines();
        }

        /// <summary>finding_info1 "${0}Level${1}${2}" with the BBO 1.9 spacing: "Bellwether   Level1   Animal".</summary>
        public static string Title(FindingEntry e)
        {
            string fmt = UiText.IniOf("formatstring.ini")?.Get("finding_info1", "fmt") ?? "${0}Level${1}${2}";
            return fmt.Replace("${0}", e.Name + "   ").Replace("${1}", e.Grade + "   ").Replace("${2}", e.Category);
        }

        void ShowLines()
        {
            for (int i = 0; i < _rows.Count; i++)
            {
                int k = _top + i;
                _rows[i].text = k < _lines.Count ? _lines[k] : "";
            }
        }
    }

    /// <summary>
    /// The HUD notice row of discoveries (wn_3dwnd message view [RE, behaviour only]): the server's "Found finding_&lt;category&gt;
    /// &lt;section&gt;" plays SE3010 (HudScreen) and queues the category's blinking icon, control.ini
    /// [Other_00000402_Other_00000447] (animal) / 446 (plant) / 445 (relic) / 448 (nature) / IDName00013027 (shells): two
    /// part12.tga frames. The row is control.ini [Other_00000454] "animation list": WorkRect 320,625,900,640, IntervalX 60,
    /// RankNum 9 - icon i sits at x = 900 - 60 (i + 1), the newest on the right, at most nine. A click opens the card
    /// (dlgFinding) and takes the icon away. The BBO 1.9 client draws the creature's own 64 x 64 picture instead; 0.70 has
    /// the category icons, which are kept.
    /// </summary>
    public sealed class FindingNoticePanel : UiPanel, IUiInit
    {
        const float Right = 900, Top = 625, Interval = 60;
        const int RankNum = 9;
        /// <summary>Frame time of the two-frame blink [estimate: the original's frame time is not established].</summary>
        const float FramePeriod = 0.5f;

        sealed class Notice
        {
            public FindingEntry Entry;
            public Sprite[] Frames;
            public Button Button;
        }

        readonly List<Notice> _notices = new List<Notice>();
        RectTransform _row;

        public IReadOnlyList<FindingEntry> Pending
        {
            get { var l = new List<FindingEntry>(); foreach (var n in _notices) l.Add(n.Entry); return l; }
        }

        public void Init()
        {
            Ui.Script += (cmd, m) =>
            {
                if (cmd.Verb != "Found") return;
                // "Found MapCityID ..." (a port found on the world map) only plays the sound
                var entry = FindingCatalog.Find(cmd.Word(0), cmd.Int(1, -1));
                if (entry != null) Add(entry);
            };
            Ui.SceneEntered += _ => { if (_notices.Count > 0) Show(); };
        }

        public void Add(FindingEntry entry)
        {
            if (entry == null) return;
            Show();
            if (_row == null) return;
            if (_notices.Count >= RankNum) Remove(_notices[0]);
            var frames = Frames(FindingCatalog.NoticeSection(entry.Catalogue));
            var n = new Notice { Entry = entry, Frames = frames };
            Sprite first = frames.Length > 0 ? frames[0] : null;
            n.Button = UiKit.IconButton(_row, 0, 0, 53, 50, first, () => Open(n), "notice");
            if (first == null) n.Button.GetComponent<Image>().color = new Color32(232, 191, 32, 255);
            UiTooltip.Attach(n.Button, "<color=" + UiTooltip.Yellow + ">" + entry.Name + "</color>\n" + entry.Category + ", level " + entry.Grade + "\n" + Core.Loc.Tr("Click: open the discovery"));
            _notices.Add(n);
            Layout();
        }

        void Open(Notice n)
        {
            Remove(n);
            Ui.Panel<FindingPanel>().Show(n.Entry);
        }

        /// <summary>Opens the oldest waiting notice (agent bridge / tests).</summary>
        public bool OpenFirst()
        {
            if (_notices.Count == 0) return false;
            Open(_notices[0]);
            return true;
        }

        void Remove(Notice n)
        {
            _notices.Remove(n);
            if (n.Button != null) UnityEngine.Object.Destroy(n.Button.gameObject);
            Layout();
            if (_notices.Count == 0) Hide();
        }

        void Layout()
        {
            // the newest notice at the right end, older ones to its left
            for (int i = 0; i < _notices.Count; i++)
            {
                var rt = (RectTransform)_notices[_notices.Count - 1 - i].Button.transform;
                rt.anchoredPosition = new Vector2(Right - Interval * (i + 1) - Left, 0);
            }
        }

        const float Left = Right - Interval * RankNum;

        static Sprite[] Frames(string section)
        {
            var s = UiText.IniOf("control.ini")?.GetSection(section);
            var frames = new List<Sprite>();
            if (s == null) return frames.ToArray();
            int count = s.GetInt("count", 0);
            for (int i = 0; i < count; i++)
            {
                string image = s.Get(i + ".image"), rect = s.Get(i + ".rect");
                if (image == null || rect == null) continue;
                string tex = System.IO.Path.GetFileNameWithoutExtension(image.Replace('\\', '/'));
                var p = rect.Split(',');
                if (p.Length < 4) continue;
                int.TryParse(p[0].Trim(), out int l); int.TryParse(p[1].Trim(), out int t);
                int.TryParse(p[2].Trim(), out int r); int.TryParse(p[3].Trim(), out int b);
                var sprite = VcoUi.Sprites.Sub(tex, l, t, r, b);
                if (sprite != null) frames.Add(sprite);
            }
            return frames.ToArray();
        }

        protected override VcoWindow Build()
        {
            var canvas = (RectTransform)VcoUi.Canvas.transform;
            // the row from WorkRect's left (900 - 60 x 9) to its right, centred like the 1024-wide original
            _row = UiKit.Node(canvas, "dlgFindingNotice", 0, 0, Interval * RankNum, 50);
            _row.anchorMin = _row.anchorMax = new Vector2(0.5f, 0f);
            _row.pivot = new Vector2(0, 1);
            _row.anchoredPosition = new Vector2(Left - 512, 768 - Top);
            var w = _row.gameObject.AddComponent<VcoWindow>();
            w.Draggable = false;
            VcoUi.Adopt("dlgFindingNotice", w);
            _row.gameObject.AddComponent<Blink>().Owner = this;
            return w;
        }

        public override void Refresh() { }

        // a HUD row, not a window: no open / close sounds (the "Found" line itself plays SE3010)
        protected override string OpenSound => null;
        protected override string CloseSound => null;

        sealed class Blink : MonoBehaviour
        {
            public FindingNoticePanel Owner;
            void Update()
            {
                if (Owner == null) return;
                int frame = Mathf.FloorToInt(Time.unscaledTime / FramePeriod);
                foreach (var n in Owner._notices)
                {
                    if (n.Button == null || n.Frames.Length < 2) continue;
                    n.Button.GetComponent<Image>().sprite = n.Frames[frame % n.Frames.Length];
                }
            }
        }
    }
}

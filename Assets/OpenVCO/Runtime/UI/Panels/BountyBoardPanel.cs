using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using OpenVCO.Core;
using OpenVCO.Game;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace OpenVCO.UI
{
    /// <summary>
    /// The notice board of a city (server docs/design/bounty-boards.md): a wooden board with its sheets pinned to it. The
    /// combat board shows six wanted posters, the crafting board one order slip for every craft. A click on a sheet brings it
    /// forward at reading size with its story and what can be done with it. The server sends the sheets as JSON
    /// ("BountyBoard Sheets ..."); the window shows once its art and portraits are ready. No NPC dialogue is involved.
    /// The board, paper, seals and emblems are our own pictures (tools/bounty-board-art); item icons and the portraits'
    /// models come from the player's 0.70 install.
    /// </summary>
    public sealed class BountyBoardPanel : UiPanel, IUiInit
    {
#pragma warning disable 0649 // Filled by JsonUtility from the BountyBoard reply
        [Serializable] sealed class Look { public string Key; public int V; }
        [Serializable] sealed class Sheet
        {
            public int Id, Difficulty, Level, Model, Photo, Amount, Carried, Yours, Silver, ChartScene;
            public long Experience;
            public float ChartX, ChartZ;
            public string Slot, Kind, State, Seal, Title, Species, Trait, Story, Place, Item, Skill, SkillName, Refusal;
            public NpcFinderController.SpawnPoint[] Spots;
            public Look[] Look;
            public string Portrait => Kind == "craft" ? null : Kind + Model + "/" + string.Join(",", (Look ?? Array.Empty<Look>()).Select(l => l.V));
        }
        [Serializable] sealed class Page { public int Board, Reset, Which; public string Kind, City, Happened; public bool Open; public Sheet[] Sheets; }
#pragma warning restore 0649

        const float W = 960, H = 700, SheetSize = 280, LargeW = 452, LargeH = 602;
        static readonly Color Ink = new Color32(48, 29, 17, 255), Faint = new Color32(62, 41, 24, 255), Red = new Color32(140, 24, 18, 255),
            Blue = new Color32(34, 66, 100, 255), Jade = new Color32(28, 96, 58, 255), Cream = new Color32(246, 228, 190, 255), Pale = new Color32(120, 110, 96, 255);
        // each sheet hangs a little crooked: x, y, degrees
        static readonly Vector3[] Hang = { new Vector3(44, 88, 1.3f), new Vector3(341, 94, -0.9f), new Vector3(637, 86, 1.9f),
            new Vector3(40, 372, -1.6f), new Vector3(338, 378, 1.0f), new Vector3(640, 371, -1.2f) };

        readonly StringBuilder _incoming = new StringBuilder();
        Page _page, _next;
        float _received;
        RectTransform _board, _large;
        Text _title, _city, _reset;
        readonly RectTransform[] _sheets = new RectTransform[6];
        int _reading, _giveUp;
        bool _drawing;
        readonly List<Tween> _tweens = new List<Tween>();
        static readonly Dictionary<string, Texture2D> Art = new Dictionary<string, Texture2D>();

        sealed class Tween { public RectTransform Rt; public CanvasGroup Group; public float Start, Length; public Action<Tween, float> Step; public bool Gone; }

        protected override string OpenSound => null;
        protected override string CloseSound => null;
        public override bool RightSlot => false;

        public void Init()
        {
            Ui.Script += (cmd, msg) =>
            {
                if (cmd.Verb != "BountyBoard" || cmd.Words.Length != 4 || cmd.Words[0] != "Sheets") return;
                var w = cmd.Words;
                if (!int.TryParse(w[1], out int offset) || !int.TryParse(w[2], out int length)) return;
                if (offset == 0) _incoming.Clear();
                if (offset != _incoming.Length || offset + w[3].Length > length) return;
                _incoming.Append(w[3]);
                if (_incoming.Length != length) return;
                Receive(JsonUtility.FromJson<Page>(Encoding.UTF8.GetString(Convert.FromBase64String(_incoming.ToString()))));
            };
            // the sheets come translated: ask for them again
            Loc.Changed += () => { if (IsOpen && _page != null) Client?.Command("Bounty open " + _page.Board); };
        }

        void Receive(Page page)
        {
            if (page?.Sheets == null || !page.Open && !IsOpen && !_drawing) return;
            _next = page;
            _drawing = true;
            foreach (string name in new[] { page.Kind == "crafting" ? "craft" : "combat" }.SelectMany(k => new[] { k + "-board", k + "-sign" })) Picture(name);
            var sitters = page.Sheets.Where(s => s.Kind != "craft" && s.Model != 0).Select(s => new BountyPortraits.Sitter
            {
                Kind = s.Kind == "sea" ? "ship" : "actor", Model = s.Model, Key = s.Portrait,
                Look = (s.Look ?? Array.Empty<Look>()).GroupBy(l => l.Key).ToDictionary(g => g.Key, g => g.First().V),
            }).ToList();
            BountyPortraits.Draw(sitters, () =>
            {
                _drawing = false;
                if (_next == null) return;
                if (!IsOpen && !Ui.Panel<NpcDialogPanel>().InRange(_next.Board)) { _next = null; return; } // walked on meanwhile
                Turn();
            });
        }

        /// <summary>Puts up the sheets that have come: torn down, stamped or simply as they are now.</summary>
        void Turn()
        {
            var old = _page;
            _page = _next;
            _next = null;
            _received = Time.unscaledTime;
            _giveUp = 0;
            TiedTo = _page.Board;
            bool other = old == null || old.Board != _page.Board || !IsOpen;
            if (other) _reading = 0;
            RectTransform torn = null;
            if (!other && _page.Happened == "torn")
            {
                int at = Array.FindIndex(old.Sheets, s => s.Id == _page.Which);
                if (at >= 0 && at < _sheets.Length) { torn = _sheets[at]; _sheets[at] = null; }
                _reading = 0;
            }
            if (!IsOpen) Show();
            else Refresh();
            if (torn != null)
            {
                int at = Array.FindIndex(old.Sheets, s => s.Id == _page.Which);
                torn.SetAsLastSibling();
                Play("tear");
                Animate(torn, 0, 0.75f, (t, k) =>
                {
                    t.Rt.localEulerAngles = new Vector3(0, 0, Hang[at].z - 26f * k);
                    t.Rt.anchoredPosition = Place(at) + new Vector2(30f * k, -460f * k * k);
                    t.Group.alpha = 1f - Mathf.Clamp01(k * 1.6f - 0.6f);
                }, gone: true);
                if (_sheets[at] != null) PinUp(_sheets[at], 0.55f);
            }
            else if (!other && _page.Happened == "taken")
            {
                Play("stamp");
                var stamp = Find(_large, "stamp") ?? Find(_sheets[Mathf.Max(0, Array.FindIndex(_page.Sheets, s => s.Id == _page.Which))], "stamp");
                if (stamp != null) Animate(stamp, 0, 0.18f, (t, k) => { t.Rt.localScale = Vector3.one * Mathf.Lerp(1.9f, 1f, k); t.Group.alpha = k; });
            }
        }

        static RectTransform Find(RectTransform parent, string name) => parent != null ? parent.Find(name) as RectTransform : null;

        void PinUp(RectTransform sheet, float wait)
            => Animate(sheet, wait, 0.22f, (t, k) => { t.Rt.localScale = Vector3.one * Mathf.Lerp(1.25f, 1f, k); t.Group.alpha = k; }, () => Play("paper"));

        void Animate(RectTransform rt, float wait, float length, Action<Tween, float> step, Action begin = null, bool gone = false)
        {
            // (no ??: Unity's missing component is an object that only == knows as null)
            if (!rt.TryGetComponent(out CanvasGroup group)) group = rt.gameObject.AddComponent<CanvasGroup>();
            var t = new Tween { Rt = rt, Group = group, Start = Time.unscaledTime + wait, Length = length, Step = step, Gone = gone };
            step(t, 0f);
            _tweens.Add(t);
            if (begin == null) return;
            var inner = t.Step;
            bool begun = false;
            t.Step = (w, k) => { if (!begun) { begun = true; begin(); } inner(w, k); };
        }

        // ---- the window -----------------------------------------------------------------------------------------------------

        protected override VcoWindow Build()
        {
            var w = UiKit.Panel("bountyBoard", "", W, H, null, null, false);
            foreach (Transform child in w.transform) child.gameObject.SetActive(false);
            UiKit.Paint(w.gameObject, UiStyle.White, new Color(0, 0, 0, 0.001f), true);
            Frame(w.transform, "shadow", -34, -28, W + 68, H + 74, Picture("shadow"), 40);
            _board = UiKit.Node(w.transform, "board", 0, 0, W, H);
            Paper(_board, "wood", 0, 0, W, H, null);
            Paper(_board, "sign", 190, 6, 580, 76, null);
            _title = Write(_board, 270, 12, 420, 36, "", 24, Cream, TextAnchor.MiddleCenter, true, 14, "title");
            _city = Write(_board, 270, 45, 420, 20, "", 14, Cream, TextAnchor.MiddleCenter, false, 11, "city");
            Shade(_title); Shade(_city);
            _reset = Write(_board, 540, H - 31, 372, 26, "", 14, Cream, TextAnchor.MiddleRight, false, 11, "reset");
            Shade(_reset);
            var close = UiKit.IconButton(w.transform, W - 37, 7, 26, 26, UiStyle.Close, () => w.RequestClose(), "btnClose");
            w.Add("btnClose", (RectTransform)close.transform);
            UiTooltip.Attach(close.targetGraphic, "Close");
            return w;
        }

        protected override void OnShow()
        {
            // the board has the screen to itself
            foreach (var p in Others().ToList()) p.Hide();
            Play("paper");
        }

        protected override void OnHide()
        {
            _reading = 0;
            _tweens.Clear();
            if (Window != null) foreach (Transform child in _board) if (child.name == "torn") UnityEngine.Object.Destroy(child.gameObject);
        }

        IEnumerable<UiPanel> Others() => Ui.Panels.Where(p => p != this && p.IsOpen
            && !(p is HudPart || p is MessageBoxPanel || p is InformationPopup || p is SysHistoryPanel));

        bool Craft => _page != null && _page.Kind == "crafting";

        public override void Refresh()
        {
            if (_page == null || Window == null) return;
            foreach (var t in _tweens.Where(t => !t.Gone).ToList()) _tweens.Remove(t);
            string kind = Craft ? "craft" : "combat";
            _board.Find("wood").GetComponent<RawImage>().texture = Picture(kind + "-board");
            _board.Find("sign").GetComponent<RawImage>().texture = Picture(kind + "-sign");
            _title.text = Loc.Tr(Craft ? "Craft Orders" : "Bounties");
            _city.text = _page.City;
            for (int i = 0; i < _sheets.Length; i++)
            {
                if (_sheets[i] != null) UnityEngine.Object.Destroy(_sheets[i].gameObject);
                _sheets[i] = i < _page.Sheets.Length ? Small(_page.Sheets[i], i) : null;
            }
            Read();
        }

        public override void Tick()
        {
            if (Window == null || _page == null) return;
            if (Others().Any()) { Hide(); return; } // another window was opened: the board makes room
            for (int i = _tweens.Count - 1; i >= 0; i--)
            {
                var t = _tweens[i];
                if (t.Rt == null) { _tweens.RemoveAt(i); continue; }
                float k = (Time.unscaledTime - t.Start) / t.Length;
                if (k < 0) continue;
                t.Step(t, Mathf.Clamp01(k));
                if (k < 1) continue;
                _tweens.Remove(t);
                if (t.Gone) UnityEngine.Object.Destroy(t.Rt.gameObject);
            }
            int left = Mathf.Max(0, _page.Reset - (int)(Time.unscaledTime - _received));
            string text = left >= 60 ? string.Format(Loc.Tr("New sheets in {0} h {1} min"), left / 3600, left / 60 % 60) : Loc.Tr("New sheets any moment now");
            if (_reset.text != text) _reset.text = text;
            if (left == 0 && !_drawing) { _page.Reset = 5; _received = Time.unscaledTime; Client?.Command("Bounty open " + _page.Board); }
        }

        // ---- a sheet on the board -------------------------------------------------------------------------------------------

        static Vector2 Place(int i) => new Vector2(Hang[i].x + SheetSize / 2, -Hang[i].y);

        RectTransform Small(Sheet s, int i)
        {
            var rt = UiKit.Node(_board, "sheet" + i, 0, 0, SheetSize, SheetSize);
            // it hangs from its pin
            rt.pivot = new Vector2(0.5f, 1f);
            rt.anchoredPosition = Place(i);
            rt.localEulerAngles = new Vector3(0, 0, Hang[i].z);
            bool locked = s.State == "locked", craft = s.Kind == "craft";
            Frame(rt, "shadow", -14, -10, SheetSize + 32, SheetSize + 34, Picture("shadow"), 30);
            var paper = Paper(rt, "paper", 0, 0, SheetSize, SheetSize, Picture(locked ? "blank" : (craft ? "slip" : "poster") + (i % 3 + 1)));
            paper.raycastTarget = true;
            if (locked) Locked(rt, s);
            else if (craft) Slip(rt, s);
            else Poster(rt, s);
            if (s.State == "taken") Stamp(rt, craft ? 62 : 14, craft ? 112 : 128, 152, 52, "Taken", Red);
            else if (s.State == "ready") Stamp(rt, 14, 128, 152, 52, "Done", Jade);
            Paper(rt, "pin", SheetSize / 2 - 14, 0, 28, 28, Picture(craft ? "pin-brass" : "pin-iron"));
            var hover = paper.gameObject.AddComponent<SheetHover>();
            hover.Sheet = rt;
            hover.Lift = !locked;
            if (!locked) hover.Click = () => { _reading = s.Id; _giveUp = 0; Play("paper"); Read(); };
            return rt;
        }

        void Poster(RectTransform p, Sheet s)
        {
            Write(p, 40, 26, 200, 32, Capitals("Wanted"), 27, Red, TextAnchor.MiddleCenter, true, 16);
            Write(p, 26, 57, 228, 34, s.Title, 16, Ink, TextAnchor.MiddleCenter, true, 11);
            Portrait(p, 26, 93, 118, s);
            Write(p, 150, 93, 104, 18, Level(s), 13, Ink, TextAnchor.MiddleCenter, true, 10);
            Write(p, 150, 111, 104, 30, s.Species, 12, Ink, TextAnchor.UpperCenter, false, 8);
            Seal(p, 159, 134, 86, s);
            Write(p, 26, 213, 228, 18, s.Place, 13, Ink, TextAnchor.MiddleCenter, false, 10);
            Write(p, 26, 231, 228, 20, Reward(s), 13, Red, TextAnchor.MiddleCenter, true, 10);
        }

        void Slip(RectTransform p, Sheet s)
        {
            Paper(p, "guild", 180, 172, 78, 78, Picture("guild")).color = new Color(1, 1, 1, 0.42f);
            Paper(p, "emblem", 24, 26, 46, 46, Emblem(s));
            Write(p, 76, 27, 180, 24, s.SkillName, 18, Ink, TextAnchor.MiddleLeft, true, 11);
            Write(p, 76, 51, 180, 18, string.Format(Loc.Tr("Skill level {0}"), s.Level), 13, Blue, TextAnchor.MiddleLeft, false, 10);
            Goods(p, 28, 84, 52, s);
            Write(p, 90, 82, 166, 34, s.Title, 15, Ink, TextAnchor.MiddleLeft, true, 10);
            Write(p, 90, 116, 166, 24, "x " + s.Amount, 18, Red, TextAnchor.MiddleLeft, true, 11);
            Write(p, 26, 148, 228, 20, Carried(s), 13, s.Carried >= s.Amount ? Jade : Faint, TextAnchor.MiddleLeft, false, 10);
            Write(p, 26, 180, 152, 18, Silver(s), 13, Ink, TextAnchor.MiddleLeft, true, 10);
            Write(p, 26, 200, 152, 34, Experience(s), 13, Ink, TextAnchor.UpperLeft, true, 10);
        }

        void Locked(RectTransform p, Sheet s)
        {
            Paper(p, "emblem", 105, 50, 70, 70, Emblem(s)).color = new Color(1, 1, 1, 0.35f);
            Write(p, 30, 126, 220, 28, s.SkillName, 18, Pale, TextAnchor.MiddleCenter, true, 11);
            Write(p, 36, 160, 208, 72, s.Refusal, 14, Pale, TextAnchor.UpperCenter, false, 11);
        }

        // ---- a sheet in the hand -----------------------------------------------------------------------------------------------

        void Read()
        {
            if (_large != null) UnityEngine.Object.Destroy(_large.parent.gameObject);
            _large = null;
            var s = _reading != 0 ? _page.Sheets.FirstOrDefault(x => x.Id == _reading) : null;
            if (s == null) { _reading = 0; return; }
            var back = UiKit.Node(Window.transform, "reading", 0, 0, W, H);
            // a click beside the sheet hangs it back
            var dim = UiKit.Paint(back.gameObject, UiStyle.White, new Color(0, 0, 0, 0.55f), true);
            var hang = dim.gameObject.AddComponent<SheetHover>();
            hang.Click = PutBack;
            Window.Find("btnClose").SetAsLastSibling();
            _large = UiKit.Node(back, "large", (W - LargeW) / 2, (H - LargeH) / 2 + 4, LargeW, LargeH);
            _large.localEulerAngles = new Vector3(0, 0, -0.5f);
            Frame(_large, "shadow", -24, -18, LargeW + 54, LargeH + 56, Picture("shadow"), 40);
            bool craft = s.Kind == "craft";
            Paper(_large, "paper", 0, 0, LargeW, LargeH, Picture(craft ? "slip-large" : "poster-large")).raycastTarget = true;
            if (craft) LargeSlip(_large, s);
            else LargePoster(_large, s);
            if (s.State == "taken") Stamp(_large, craft ? 236 : 36, craft ? 246 : 226, 206, 70, "Taken", Red);
            else if (s.State == "ready") Stamp(_large, 36, 226, 206, 70, "Done", Jade);
            Deeds(_large, s);
            Paper(_large, "pin", LargeW / 2 - 16, 2, 32, 32, Picture(craft ? "pin-brass" : "pin-iron"));
        }

        void PutBack() { _reading = 0; _giveUp = 0; Play("paper"); Read(); }

        void LargePoster(RectTransform p, Sheet s)
        {
            Write(p, 60, 34, 332, 46, Capitals("Wanted"), 42, Red, TextAnchor.MiddleCenter, true, 24);
            Write(p, 40, 80, 372, 48, s.Title, 23, Ink, TextAnchor.MiddleCenter, true, 14);
            Portrait(p, 42, 132, 206, s);
            Seal(p, 282, 128, 112, s);
            Write(p, 258, 242, 160, 20, Level(s), 16, Ink, TextAnchor.MiddleCenter, true, 11);
            Write(p, 258, 262, 160, 18, string.Format(Loc.Tr("Yours: {0}"), s.Yours), 13, Faint, TextAnchor.MiddleCenter, false, 10);
            Write(p, 258, 282, 160, 56, string.IsNullOrEmpty(s.Trait) ? s.Species : s.Species + "\n" + s.Trait, 14, Ink, TextAnchor.UpperCenter, false, 10);
            Write(p, 40, 344, 372, 22, s.Place, 16, Ink, TextAnchor.MiddleCenter, true, 11);
            Write(p, 44, 370, 364, 92, s.Story, 15, Ink, TextAnchor.UpperLeft, false, 11);
            Write(p, 40, 466, 372, 22, Reward(s), 16, Red, TextAnchor.MiddleCenter, true, 11);
        }

        void LargeSlip(RectTransform p, Sheet s)
        {
            Paper(p, "guild", 286, 224, 130, 130, Picture("guild")).color = new Color(1, 1, 1, 0.42f);
            Paper(p, "emblem", 42, 40, 78, 78, Emblem(s));
            Write(p, 134, 42, 278, 40, s.SkillName, 28, Ink, TextAnchor.MiddleLeft, true, 15);
            Write(p, 134, 84, 278, 24, string.Format(Loc.Tr("Skill level {0}, yours: {1}"), s.Level, s.Yours), 15, Blue, TextAnchor.MiddleLeft, false, 11);
            Goods(p, 46, 140, 72, s);
            Write(p, 134, 136, 278, 46, s.Title, 20, Ink, TextAnchor.MiddleLeft, true, 13);
            Write(p, 134, 184, 278, 30, "x " + s.Amount, 24, Red, TextAnchor.MiddleLeft, true, 14);
            Write(p, 46, 232, 236, 24, Carried(s), 15, s.Carried >= s.Amount ? Jade : Faint, TextAnchor.MiddleLeft, true, 11);
            Write(p, 46, 262, 236, 24, Silver(s), 15, Ink, TextAnchor.MiddleLeft, true, 11);
            Write(p, 46, 288, 236, 40, Experience(s), 15, Ink, TextAnchor.UpperLeft, true, 11);
            Write(p, 46, 346, 360, 100, s.Story, 15, Ink, TextAnchor.UpperLeft, false, 11);
            Write(p, 46, 450, 360, 38, Loc.Tr("Made by you or bought: any will do."), 13, Faint, TextAnchor.MiddleLeft, false, 10);
        }

        void Deeds(RectTransform p, Sheet s)
        {
            bool craft = s.Kind == "craft";
            string why = "";
            void Order(string verb) => Client?.Command("Bounty " + verb + " " + _page.Board + " " + s.Id);
            if (s.State == "open")
            {
                why = s.Refusal;
                Plaque(p, 66, 496, 154, Loc.Tr("Accept"), () => Order("accept"), string.IsNullOrEmpty(why));
                Plaque(p, 232, 496, 154, Loc.Tr("Hang it back"), PutBack);
            }
            else if (s.State == "ready")
            {
                Plaque(p, 66, 496, 154, Loc.Tr("Claim reward"), () => Order("claim"));
                Plaque(p, 232, 496, 154, Loc.Tr("Hang it back"), PutBack);
            }
            else
            {
                void GiveUp() { if (_giveUp == s.Id) { _giveUp = 0; Order("abandon"); } else { _giveUp = s.Id; Read(); } }
                string give = Loc.Tr(_giveUp == s.Id ? "Really give up?" : "Give up");
                if (craft)
                {
                    bool enough = s.Carried >= s.Amount;
                    if (!enough) why = string.Format(Loc.Tr("You still need {0} more."), s.Amount - s.Carried);
                    Plaque(p, 66, 496, 154, Loc.Tr("Hand in"), () => Order("handin"), enough);
                    Plaque(p, 232, 496, 154, give, GiveUp);
                }
                else
                {
                    Plaque(p, 38, 496, 120, Loc.Tr("Show on map"), () => ShowOnMap(s), s.Spots != null && s.Spots.Length > 0);
                    Plaque(p, 166, 496, 120, Loc.Tr("Go there"), () => GoThere(s), s.Spots != null && s.Spots.Length > 0);
                    Plaque(p, 294, 496, 120, give, GiveUp);
                }
            }
            Write(p, 44, 538, 364, 32, why, 13, Red, TextAnchor.UpperCenter, false, 10, "why");
        }

        void ShowOnMap(Sheet s)
        {
            var spot = s.Spots[0];
            Hide();
            BountyMark.Show(Ui, s.Title, spot.Scene, new Vector2(spot.X, spot.Z), s.ChartScene, new Vector2(s.ChartX, s.ChartZ));
        }

        void GoThere(Sheet s)
        {
            if (NpcFinderController.Instance.TravelToHunt(s.Title, s.Spots)) Hide();
        }

        // ---- words ----------------------------------------------------------------------------------------------------------------

        /// <summary>The translated word in capitals (the Turkish i has its own).</summary>
        static string Capitals(string word) => Loc.Tr(word).ToUpper(Loc.Language == "tr" ? new CultureInfo("tr-TR") : CultureInfo.InvariantCulture);

        static string Number(long n) => n.ToString("#,0", CultureInfo.InvariantCulture);
        static string Level(Sheet s) => string.Format(Loc.Tr("Level {0}"), s.Level);
        static string Silver(Sheet s) => string.Format(Loc.Tr("{0} silver coins"), Number(s.Silver));
        static string Experience(Sheet s) => string.Format(Loc.Tr("{0} experience"), Number(s.Experience));
        static string Reward(Sheet s) => Silver(s) + "  \u2022  " + Experience(s);
        static string Carried(Sheet s) => string.Format(Loc.Tr("You carry {0} of {1}."), s.Carried, s.Amount);

        // ---- parts ----------------------------------------------------------------------------------------------------------------

        static Texture2D Picture(string name)
        {
            if (Art.TryGetValue(name, out var t) && t != null) return t;
            return Art[name] = Resources.Load<Texture2D>("OpenVCO/BountyBoard/" + name);
        }

        static Texture2D Emblem(Sheet s) => Picture("craft-" + (s.Skill ?? "").Replace("SKILL_", "").ToLowerInvariant());

        static RawImage Paper(Transform parent, string name, float x, float y, float w, float h, Texture texture)
        {
            var img = UiKit.Node(parent, name, x, y, w, h).gameObject.AddComponent<RawImage>();
            img.texture = texture;
            img.raycastTarget = false;
            return img;
        }

        static readonly Dictionary<string, Sprite> Slices = new Dictionary<string, Sprite>();
        static Image Frame(Transform parent, string name, float x, float y, float w, float h, Texture2D t, float border)
        {
            if (t != null && (!Slices.TryGetValue(t.name, out var sprite) || sprite == null))
                Slices[t.name] = Sprite.Create(t, new Rect(0, 0, t.width, t.height), new Vector2(0.5f, 0.5f), 100, 0, SpriteMeshType.FullRect, Vector4.one * Mathf.Min(border, t.height / 2f - 2));
            return UiKit.Image(parent, name, x, y, w, h, t != null ? Slices[t.name] : null, t != null ? Color.white : new Color(0, 0, 0, 0));
        }

        void Portrait(RectTransform p, float x, float y, float size, Sheet s)
        {
            var well = UiKit.Image(p, "well", x, y, size, size, UiStyle.White, new Color(0.35f, 0.22f, 0.10f, 0.13f));
            foreach (var (ex, ey, ew, eh) in new[] { (0f, 0f, size, 1.5f), (0f, size - 1.5f, size, 1.5f), (0f, 0f, 1.5f, size), (size - 1.5f, 0f, 1.5f, size) })
                UiKit.Image(well.transform, "line", ex, ey, ew, eh, UiStyle.White, new Color(0.20f, 0.12f, 0.07f, 0.75f));
            var face = BountyPortraits.Of(s.Portrait);
            if (face != null) Paper(well.transform, "portrait", 2, 2, size - 4, size - 4, face);
            else Write((RectTransform)well.transform, 6, 6, size - 12, size - 12, Loc.Tr("No likeness known"), 13, Faint, TextAnchor.MiddleCenter, false, 10);
        }

        void Seal(RectTransform p, float x, float y, float size, Sheet s)
        {
            int d = Mathf.Clamp(s.Difficulty, 0, 2);
            Paper(p, "seal", x, y, size, size, Picture("seal" + d));
            var word = Write(p, x + size * 0.17f, y + size * 0.47f, size * 0.66f, size * 0.22f, s.Seal, Mathf.RoundToInt(size * 0.17f), Cream, TextAnchor.MiddleCenter, true, 9);
            Shade(word);
        }

        void Goods(RectTransform p, float x, float y, float size, Sheet s)
        {
            UiKit.Image(p, "well", x, y, size, size, UiStyle.White, new Color(0.25f, 0.17f, 0.10f, 0.82f));
            var icon = VcoUi.Sprites.Icon(s.Photo);
            if (icon != null) UiKit.Image(p, "item", x + 3, y + 3, size - 6, size - 6, icon);
        }

        void Stamp(RectTransform p, float x, float y, float w, float h, string word, Color ink)
        {
            var rt = UiKit.Node(p, "stamp", 0, 0, w, h);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = new Vector2(x + w / 2, -y - h / 2);
            rt.localEulerAngles = new Vector3(0, 0, 13f);
            Paper(rt, "frame", 0, 0, w, h, Picture("stamp")).color = ink;
            Write(rt, 15, 10, w - 30, h - 20, Capitals(word), Mathf.RoundToInt(h * 0.48f), ink, TextAnchor.MiddleCenter, true, 14);
        }

        void Plaque(RectTransform p, float x, float y, float w, string caption, Action click, bool on = true)
        {
            var img = Frame(p, "plaque", x, y, w, 36, Picture("button"), 20);
            img.raycastTarget = true;
            var b = img.gameObject.AddComponent<Button>();
            b.targetGraphic = img;
            UiKit.Tint(b);
            b.interactable = on;
            var nav = b.navigation;
            nav.mode = Navigation.Mode.None;
            b.navigation = nav;
            b.onClick.AddListener(() => click());
            Shade(Write(img.rectTransform, 6, 3, w - 12, 30, caption, w < 130 ? 14 : 15, on ? Cream : new Color(0.78f, 0.72f, 0.62f, 0.8f), TextAnchor.MiddleCenter, true, 10));
        }

        static void Shade(Text t)
        {
            var s = t.gameObject.AddComponent<Shadow>();
            s.effectColor = new Color(0, 0, 0, 0.75f);
            s.effectDistance = new Vector2(1, -1);
        }

        // ---- lettering: a serif of the player's system, shrunk until the text fits its place on the sheet ----------------------------

        static Font _serif, _brush;
        static Font Lettering
        {
            get
            {
                if (!Loc.Cjk)
                    return _serif != null ? _serif : _serif = Font.CreateDynamicFontFromOSFont(new[] { "Georgia", "Palatino Linotype", "Times New Roman", "Liberation Serif", "DejaVu Serif", "Arial" }, 16);
                if (_brush == null) _brush = Resources.Load<Font>("OpenVCO/Fonts/NotoSansSC-Regular");
                return _brush != null ? _brush : _brush = Font.CreateDynamicFontFromOSFont(new[] { "KaiTi", "SimSun", "Microsoft YaHei", "Arial Unicode MS" }, 16);
            }
        }

        static Text Write(RectTransform parent, float x, float y, float w, float h, string text, int size, Color color, TextAnchor anchor, bool bold = false,
            int least = 0, string name = "text")
        {
            var t = UiKit.Node(parent, name, x, y, w, h).gameObject.AddComponent<Text>();
            t.font = Lettering;
            t.fontSize = size;
            t.fontStyle = bold ? FontStyle.Bold : FontStyle.Normal;
            t.color = color;
            t.alignment = anchor;
            t.supportRichText = false;
            t.raycastTarget = false;
            t.horizontalOverflow = HorizontalWrapMode.Wrap;
            t.verticalOverflow = VerticalWrapMode.Truncate;
            t.lineSpacing = 0.95f;
            if (least > 0)
            {
                t.resizeTextForBestFit = true;
                t.resizeTextMinSize = Mathf.Min(least, size);
                t.resizeTextMaxSize = size;
            }
            t.text = text ?? "";
            if (least > 0 && !Loc.Cjk) KeepWordsWhole(t, w);
            return t;
        }

        /// <summary>Best fit only looks at the height and splits a word wider than its place ("ANGENOMM EN"): such a word is broken after its
        /// hyphen, and when it has none (or that is not enough) the lettering is made small enough for it.</summary>
        static void KeepWordsWhole(Text t, float width)
        {
            var fit = t.GetGenerationSettings(Vector2.zero);
            fit.resizeTextForBestFit = false;
            fit.horizontalOverflow = HorizontalWrapMode.Overflow;
            fit.fontSize = t.fontSize;
            var measure = t.cachedTextGeneratorForLayout;
            float Wide(string word) => measure.GetPreferredWidth(word, fit) / t.pixelsPerUnit;
            if (t.text.IndexOf('-') > 0)
                t.text = string.Join(" ", t.text.Split(' ').Select(word => Wide(word) * 0.85f > width ? word.Replace("-", "-\n") : word));
            float widest = t.text.Split(' ', '\n').Select(Wide).DefaultIfEmpty(0).Max();
            if (widest <= width) return;
            t.resizeTextMaxSize = Mathf.Max(7, Mathf.FloorToInt(t.fontSize * width / widest * 0.97f));
            t.resizeTextMinSize = Mathf.Min(t.resizeTextMinSize, t.resizeTextMaxSize);
        }

        // ---- sounds: our own (tools/bounty-board-art/make_sounds.py) ----------------------------------------------------------------

        AudioSource _voice;
        void Play(string name)
        {
            float volume = Audio.VcoAudio.SfxVolume * 0.6f;
            var clip = volume > 0.001f ? Resources.Load<AudioClip>("OpenVCO/BountyBoard/" + name) : null;
            if (clip == null) return;
            if (_voice == null)
            {
                var go = new GameObject("[BountyBoardSounds]");
                UnityEngine.Object.DontDestroyOnLoad(go);
                _voice = go.AddComponent<AudioSource>();
                _voice.spatialBlend = 0;
                _voice.playOnAwake = false;
            }
            _voice.PlayOneShot(clip, volume);
        }
    }

    /// <summary>A pinned sheet under the pointer: it lifts a little off the board; a click takes it down to read.</summary>
    public sealed class SheetHover : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IPointerClickHandler
    {
        public RectTransform Sheet;
        public bool Lift;
        public Action Click;
        bool _over;
        float _raised;

        public void OnPointerEnter(PointerEventData e) => _over = true;
        public void OnPointerExit(PointerEventData e) => _over = false;
        public void OnPointerClick(PointerEventData e) { if (e.button == PointerEventData.InputButton.Left) Click?.Invoke(); }
        void OnDisable() { _over = false; }

        void Update()
        {
            if (Sheet == null || !Lift) return;
            float to = _over ? 1f : 0f;
            if (Mathf.Approximately(_raised, to)) return;
            _raised = Mathf.MoveTowards(_raised, to, Time.unscaledDeltaTime * 8f);
            Sheet.localScale = Vector3.one * (1f + 0.035f * _raised);
            var shadow = Sheet.Find("shadow") as RectTransform;
            if (shadow != null) shadow.anchoredPosition = new Vector2(-14 + 7 * _raised, 10 - 9 * _raised);
            var paper = GetComponent<Graphic>();
            if (paper != null) paper.color = Color.Lerp(new Color(0.94f, 0.94f, 0.94f), Color.white, _raised);
        }
    }
}

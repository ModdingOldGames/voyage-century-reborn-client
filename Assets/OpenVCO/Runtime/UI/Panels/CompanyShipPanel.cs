using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using OpenVCO.Client;
using OpenVCO.Core;
using OpenVCO.Game;
using OpenVCO.ItemModels;
using UnityEngine;
using UnityEngine.UI;
using static OpenVCO.UI.TimberKit;

namespace OpenVCO.UI
{
    /// <summary>
    /// The window of a company's shipwright (server docs/design/organisations.md 8.5, ours): the five grades of the company's
    /// ship, the chosen one in a picture that turns, her values beside those of the ship one sails, what she needs, and one
    /// button. The server sends numbers and codes ("CompanyShip Window", docs/design/company-ships-protocol.md) and checks all
    /// of it again when the button is pressed; the words are here. Buying asks once more, with "Not now" lit.
    /// </summary>
    public sealed class CompanyShipPanel : UiPanel, IUiInit
    {
#pragma warning disable 0649 // Filled by JsonUtility
        [Serializable] internal sealed class Values { public int Grade, Hull, Sail, Load, Cannons, Sailors, Fight, Structure, Move; }
        [Serializable] internal sealed class Need { public string Kind, Skill; public long Have, Want; public bool Met; }
        [Serializable] internal sealed class Material { public string Kind, Item; public int Level; public long Want, Have, Bag, Hold, Warehouse, Account; }
        [Serializable] internal sealed class Places { public long Bag, Hold, Warehouse, Account; }
        [Serializable] internal sealed class YardAt { public int Npc, Scene; public float X, Z; }
        [Serializable]
        internal sealed class GradeOf
        {
            public int Grade, Rank, Tier, Model, Look, SailTex, Color, MastFront, MastMiddle, MastBack;
            public string Type, NewName, State, Missing;
            public long Have, Want, ExpLost;
            public Values Values;
            public Need[] Needs;
            public Material[] Materials;
            public Places Take;
        }
        [Serializable]
        internal sealed class Page
        {
            public int Serial, Npc, Company, Rank, Owned, Next, Fleet, FleetMax;
            public string Key, Name, City, ShipName, ShipPort, Join;
            public bool Sailing, Fitted;
            public YardAt Yard;
            public Values Now;
            public GradeOf[] Grades;
        }
        [Serializable] internal sealed class Answer { public int Grade; public bool Bought; public string ShipName, Port, State, Missing; public long Have, Want; }
#pragma warning restore 0649

        const float W = 740, H = 574, AskW = 496, At = 24, Wide = W - 2 * At;
        static readonly Color Ink = TimberYard.Ink, Cream = TimberYard.Cream, Gilt = TimberYard.Gilt,
            Pale = new Color32(200, 190, 165, 255), Dark = new Color32(138, 131, 116, 255), Rust = new Color32(122, 31, 14, 255),
            Good = new Color32(30, 92, 40, 255), Bad = new Color32(150, 30, 20, 255), Yours = new Color32(170, 230, 140, 255), Refusal = new Color32(255, 140, 112, 255);
        static readonly string[] Roman = { "", "I", "II", "III", "IV", "V" };
        // apart from the other dolls (0/3000/12000, -2000): each camera sees the whole layer
        static readonly Vector3 DollAt = new Vector3(3000, -2400, 0);

        Page _page;
        int _grade;
        bool _asking;
        string _notice;
        bool _noticeGood;
        float _noticeUntil, _shownAt, _busyUntil;
        RectTransform _body;
        readonly BoardKeys _keys = new BoardKeys();
        readonly Dictionary<string, StringBuilder> _incoming = new Dictionary<string, StringBuilder>();
        ShipDoll _doll;
        readonly ShipDoll[] _small = new ShipDoll[6];

        static bool Large => ClientConfig.Current.ConversationTextSize > 0;
        static int Size(int s) => Large ? s + 2 : s;
        GradeOf Chosen => _page?.Grades?.FirstOrDefault(g => g.Grade == _grade);
        static string Grade(int g) => string.Format(Loc.Tr("Grade {0}"), Roman[Mathf.Clamp(g, 0, 5)]);

        /// <summary>"Black Pennant Company, grade III" for a ship's S/Company; "" for any other ship.</summary>
        internal static string Label(int mark)
        {
            int company = CompanyShips.Company(mark);
            if (company == 0) return "";
            string name = company == CompanyShips.EastIndia ? "East India Company" : company == CompanyShips.Astrolabe ? "Astrolabe Society" : "Black Pennant Company";
            return string.Format(Loc.Tr("{0}, grade {1}"), Loc.Tr(name), Roman[CompanyShips.Grade(mark)]);
        }

        internal override bool HasArrows => true;
        internal override bool HasDigits => true;
        internal override void Restyle() { if (Window == null) return; Hide(); _body = null; Dispose(); }
        protected override VcoWindow Build() => Bare("dlgCompanyShip", W, H, 142, 20);

        public void Init()
        {
            Ui.Script += (cmd, m) => { if (cmd.Verb == "CompanyShip") Receive(cmd); };
            Loc.Changed += () => { if (IsOpen) Client?.Command("CompanyShip look"); };
        }

        // ---- the server's messages ---------------------------------------------------------------------------------------

        void Receive(ScriptCommand cmd)
        {
            var w = cmd.Words;
            if (w.Length != 4 || !int.TryParse(w[1], out int offset) || !int.TryParse(w[2], out int length)) return;
            if (!_incoming.TryGetValue(w[0], out var sb)) _incoming[w[0]] = sb = new StringBuilder();
            if (offset == 0) sb.Clear();
            if (offset != sb.Length || offset + w[3].Length > length) return;
            sb.Append(w[3]);
            if (sb.Length != length) return;
            string json = Encoding.UTF8.GetString(Convert.FromBase64String(sb.ToString()));
            sb.Clear();
            if (w[0] == "Window") Take(JsonUtility.FromJson<Page>(json));
            else if (w[0] == "Done") Say(Done(JsonUtility.FromJson<Answer>(json)), true);
            else if (w[0] == "Refused") Say(Refused(JsonUtility.FromJson<Answer>(json)), false);
        }

        /// <summary>Shows a page; the grade that can come next is chosen when the window opens or his ship has changed.</summary>
        internal void Take(Page page)
        {
            if (page?.Grades == null || page.Grades.Length == 0) return;
            bool fresh = !IsOpen || _page == null || _page.Company != page.Company || _page.Owned != page.Owned;
            _page = page;
            _asking = false;
            _busyUntil = 0;
            if (fresh) _grade = page.Next > 0 ? page.Next : Mathf.Max(1, page.Owned);
            if (IsOpen) { Refresh(); return; }
            _keys.Clear();
            _notice = null;
            TieToDialogueNpc();
            Show();
        }

        void Say(string words, bool good)
        {
            _notice = words;
            _noticeGood = good;
            _noticeUntil = Time.unscaledTime + 8;
            _asking = false;
            if (IsOpen) Refresh();
        }

        static string Done(Answer a) => a.Bought ? string.Format(Loc.Tr("The grade {0} ship is yours. She waits in the dock of {1}."), Roman[Mathf.Clamp(a.Grade, 0, 5)], a.Port)
            : string.Format(Loc.Tr("Your ship is rebuilt. She is grade {0} now."), Roman[Mathf.Clamp(a.Grade, 0, 5)]);

        string Refused(Answer a) => a.State == "busy" ? Loc.Tr("Finish your trade, stall or fight first.") : Button(a.State, a.Missing, a.Have, a.Want, null);

        // ---- opening and closing -----------------------------------------------------------------------------------------

        protected override void OnShow()
        {
            _shownAt = Time.unscaledTime;
            Ui.Panel<NpcDialogPanel>().Hide();
            var w = (RectTransform)Window.transform;
            w.anchoredPosition = new Vector2(Mathf.Max(0, Mathf.Round((((RectTransform)w.parent).rect.width - W) / 2)), -20);
            UiDragHandle.Clamp(w);
        }

        protected override void OnHide()
        {
            UiTooltip.Hide();
            _asking = false;
            if (_doll != null) { UnityEngine.Object.Destroy(_doll.gameObject); _doll = null; }
            for (int i = 0; i < _small.Length; i++) if (_small[i] != null) { UnityEngine.Object.Destroy(_small[i].gameObject); _small[i] = null; }
        }

        protected internal override int MenuNpc => TiedTo;

        /// <summary>X and Esc: from the question back to the ships, else back to the shipwright.</summary>
        internal override void Dismiss()
        {
            if (_asking) { Ask(false); return; }
            Client?.Command("CompanyShip close");
            base.Dismiss();
        }

        protected override void OnWalkedAway() { Client?.Command("CompanyShip close"); ByeToTiedNpc(); }

        public override void Tick()
        {
            if (!IsOpen || _body == null) return;
            if (_notice != null && Time.unscaledTime > _noticeUntil) { _notice = null; if (!_asking) Refresh(); }
        }

        // ---- keys -------------------------------------------------------------------------------------------------------

        internal override bool KeyIn(string key)
        {
            if (_page == null) return false;
            // nothing is bought in the first quarter of a second of a page: a double press answers one
            bool early = Time.unscaledTime - _shownAt < 0.25f;
            switch (key)
            {
                case "pageup": if (_asking) return false; _doll?.Turn(-30); return true;
                case "pagedown": if (_asking) return false; _doll?.Turn(30); return true;
                case "back": Dismiss(); return true;
                case "left": case "right":
                    if (_asking) return _keys.Press(key == "left" ? "up" : "down");
                    Choose(Mathf.Clamp(_grade + (key == "left" ? -1 : 1), 1, _page.Grades.Length));
                    return true;
                case "enter": return early && _keys.At >= 0 || _keys.Press(key);
                case "up": case "down": return _keys.Press(key);
            }
            if (!int.TryParse(key, out int n)) return false;
            if (_asking)
            {
                if (n == 1 && !early) Buy();
                else if (n == 2) Ask(false);
                return n <= 2;
            }
            if (n < 1 || n > _page.Grades.Length) return false;
            Choose(n);
            return true;
        }

        void Choose(int grade)
        {
            if (grade == _grade) return;
            _grade = grade;
            Audio.VcoAudio.Click("SE3027");
            _doll?.ResetView();
            Refresh();
            if (_keys.At >= 0) _keys.Light(grade - 1); // one lit board, the chosen one
        }

        void Ask(bool on)
        {
            _asking = on;
            _shownAt = Time.unscaledTime;
            Refresh();
        }

        void Buy()
        {
            if (Time.unscaledTime < _busyUntil || !(Chosen is GradeOf g)) return;
            _busyUntil = Time.unscaledTime + 5;
            Client?.Command("CompanyShip take " + _page.Serial.ToString(CultureInfo.InvariantCulture) + " " + g.Grade);
            Ask(false);
        }

        // ---- words ------------------------------------------------------------------------------------------------------

        static string N(long v) => UiText.Money(v);

        static string Button(string state, string missing, long have, long want, Page page, GradeOf g = null)
        {
            switch (state)
            {
                case "buy": return string.Format(Loc.Tr("Buy grade {0}"), Roman[g?.Grade ?? 1]);
                case "upgrade": return string.Format(Loc.Tr("Upgrade to grade {0}"), Roman[g?.Grade ?? 1]);
                case "own": return Loc.Tr("This is your ship");
                case "had": return Loc.Tr("Already replaced");
                case "member": return Loc.Tr("For members only");
                case "away": return Loc.Tr("For active members only");
                case "rank": return string.Format(Loc.Tr("Rank {0} needed"), want);
                case "order": return string.Format(Loc.Tr("Grade {0} comes first"), Roman[Mathf.Clamp((int)want, 1, 5)]);
                case "place": return Loc.Tr("No free place");
                case "way": return Loc.Tr("still under way");
                case "port": return page != null && !string.IsNullOrEmpty(page.ShipPort) ? string.Format(Loc.Tr("Your ship is in {0}"), page.ShipPort) : Loc.Tr("Your ship is in another port");
                case "sea": return Loc.Tr("Your ship is at sea");
                case "closed": return Loc.Tr("Not open yet");
                case "missing":
                    if (missing == "silver") return Loc.Tr("Not enough silver");
                    if (missing == "timber") return Loc.Tr("Not enough timber");
                    if (missing == "metal") return Loc.Tr("Not enough metal");
                    var need = g?.Needs?.FirstOrDefault(n => !n.Met && (n.Kind == "skill" || n.Kind == "voyage"));
                    return need != null ? string.Format(Loc.Tr("{0} {1} needed"), SkillName(need), need.Want) : Loc.Tr("Skill too low");
                default: return "";
            }
        }

        static string SkillName(Need n) => Loc.Tr(UiText.Skill(n.Kind == "voyage" ? "Voyage" : n.Skill));

        string Line(GradeOf g)
        {
            switch (g.State)
            {
                case "own": return _page.ShipName;
                case "top": return Loc.Tr("The highest grade. Tier 10 is built from a normal ship at a shipyard.");
                case "had": return Loc.Tr("Your ship is a higher grade already.");
                case "member": return _page.Join ?? "";
                case "away": return Loc.Tr("The ship and her levels stay yours until you come back.");
                case "rank": return string.Format(Loc.Tr("Your rank is {0}. Rank {1} is needed."), g.Have, g.Want);
                case "order": return Loc.Tr("The grades come one after the other.");
                case "place": return string.Format(Loc.Tr("You own {0} of {1} ships. The Shipyard Master in the port buys ships."), g.Have, g.Want);
                case "way": return Loc.Tr("Wait until she is in.");
                case "port": case "sea": return string.Format(Loc.Tr("Bring her to {0} first."), _page.City);
                case "closed": return "";
                default:
                    return _page.Owned > 0 ? string.Format(Loc.Tr("Your grade {0} ship is rebuilt. Her levels stay hers."), Roman[_page.Owned])
                        : string.Format(Loc.Tr("She takes a free place in your fleet: {0} of {1} are taken."), _page.Fleet, _page.FleetMax);
            }
        }

        // ---- drawing ----------------------------------------------------------------------------------------------------

        public override void Refresh()
        {
            if (Window == null || _page == null || Chosen == null) return;
            int lit = _keys.At, had = _keys.Count;
            var body = TimberYard.Clean(Window, ref _body, _keys);
            var w = (RectTransform)Window.transform;
            if (_doll != null) _doll.Active = !_asking;
            if (_asking) { Question(body); return; }
            Centre(w, W, H);
            var g = Chosen;
            Ground(body, W, H);
            Header(body);
            for (int i = 0; i < _page.Grades.Length; i++) Tab(body, i, _page.Grades[i]);
            Picture(body, g);
            Numbers(body, g);
            Needs(body, g);
            Foot(body, g);
            Timber(body, W, H);
            TimberKit.Close(body, W, Dismiss, "Close");
            UiDragHandle.Clamp(w);
            if (lit >= 0 && had > 0 && lit < _keys.Count) _keys.Light(lit);
        }

        /// <summary>The window's new size about the middle it had.</summary>
        static void Centre(RectTransform w, float width, float height)
        {
            w.anchoredPosition += new Vector2(Mathf.Round((w.sizeDelta.x - width) / 2), 0);
            w.sizeDelta = new Vector2(width, height);
        }

        static void Ground(RectTransform body, float w, float h) => Frame(body, w, h, null, null);

        (Color32 Line, string Title) Look()
        {
            switch (_page.Company)
            {
                case CompanyShips.EastIndia: return (new Color32(43, 74, 150, 255), "Shipwright of the East India Company");
                case CompanyShips.Astrolabe: return (new Color32(47, 122, 104, 255), "Shipwright of the Astrolabe Society");
                default: return (new Color32(168, 34, 47, 255), "Shipwright of the Black Pennant");
            }
        }

        void Header(RectTransform body)
        {
            var (colour, title) = Look();
            const float px = Inner + 9, py = Inner + 1, nx = Inner + 69, nw = W - 140;
            UiKit.Image(body, "well", px + 4, py + 4, 48, 48, UiStyle.White, new Color32(24, 18, 14, 255));
            TimberKit.Picture(body, "badge", px + 7, py + 7, 42, 42, "OpenVCO/Companies/" + _page.Key);
            var frame = VcoUi.Sprites.Sub("part003", 4, 60, 58, 114);
            if (frame != null) UiKit.Image(body, "badgeFrame", px, py, 56, 56, frame);
            TimberKit.Picture(body, "plank", nx, Inner + 6, nw, 46, "name");
            var name = Write(body, nx + 20, Inner + 9, nw - 40, 23, Loc.Tr(title), 21, Color.white, TextAnchor.MiddleCenter, true, "lblTitle", heading: true);
            Smaller(name, nw - 40, 14);
            name.gameObject.AddComponent<TextGradient>();
            Outlined(name);
            Fit(body, nx + 14, Inner + 32, nw - 28, 16, _page.Name + ", " + _page.City, 13, Cream, TextAnchor.MiddleCenter);
            foreach (var (y, h, shade) in new[] { (76f, 4f, 1f), (77.5f, 1f, 0.45f) })
                UiKit.Image(body, "company", At, y, Wide, h, UiStyle.White, new Color(colour.r / 255f * shade, colour.g / 255f * shade, colour.b / 255f * shade, 1)).raycastTarget = false;
        }

        /// <summary>One of the five grades: her number, how it stands with her, and a small picture.</summary>
        void Tab(RectTransform body, int i, GradeOf g)
        {
            const float each = 139, w = 135, h = 61, y = 84;
            bool chosen = g.Grade == _grade, own = g.State == "own" || g.State == "top", had = g.State == "had", next = g.Grade == _page.Next && g.State != "member" && g.State != "rank" && g.State != "closed" && g.State != "away";
            bool locked = !own && !had && !next;
            string wood = locked ? "OpenVCO/Companies/locked" : "OpenVCO/Companies/grade"; // a locked one may be looked at as well
            var board = Board(body, "grade" + g.Grade, At + i * each, y, w, h, wood);
            var plate = TimberKit.Picture(board.Words, "plate", 6, 6, 24, 24, !locked ? "plate" : chosen ? "plate-lit" : "plate-off");
            var number = Write(board.Words, 6, 6, 24, 24, Roman[g.Grade], g.Grade == 3 ? 12 : 13, Gilt, TextAnchor.MiddleCenter, true);
            var ship = SmallShip(g);
            if (ship != null)
            {
                var pic = UiKit.Node(board.Words, "ship", w - 67, 4, 62, 52).gameObject.AddComponent<RawImage>();
                pic.texture = ship.Texture;
                pic.raycastTarget = false;
                pic.color = locked ? new Color(0.62f, 0.6f, 0.6f, 0.95f) : Color.white;
            }
            if (locked) TimberKit.Picture(board.Words, "lock", 33, 10, 13, 16, "OpenVCO/Companies/lock");
            var words = Write(board.Words, 8, 31, 66, 15, Grade(g.Grade), 13, Cream, TextAnchor.MiddleLeft, true);
            Smaller(words, 66, 10);
            Outlined(words);
            string note = own ? Loc.Tr("your ship") : had ? Loc.Tr("replaced") : next ? Loc.Tr("next") : string.Format(Loc.Tr("Rank {0}"), g.Rank);
            var small = Write(board.Words, 8, 44, 70, 13, note, 11, Pale, TextAnchor.MiddleLeft);
            Smaller(small, 70, 9);
            Outlined(small);
            void Go() { Choose(g.Grade); }
            board.Answer.Chosen = chosen;
            board.Answer.Set(board.Face, locked ? null : plate, board.Words, words, null, locked ? null : number, wood, false, chosen);
            if (locked && !chosen) number.color = Dark;
            board.Answer.Hover = on => { board.Answer.Lit = on; words.color = locked && !chosen && !on ? Dark : Cream; };
            board.Answer.Go = Go;
            words.color = locked && !chosen ? Dark : Cream;
            small.color = own ? Yours : locked && !chosen ? Dark : Pale;
            _keys.Add(board.Answer, Go);
            Window.Know(board.Face);
            string tip = Grade(g.Grade) + "\n" + Loc.Tr(UiText.Get(g.Type)) + ", " + string.Format(Loc.Tr("level {0}"), g.Tier) + "\n" + string.Format(Loc.Tr("Rank {0}"), g.Rank);
            UiTooltip.Attach(board.Face, () => tip);
        }

        static void Dress(ShipDoll doll, GradeOf g)
        {
            doll.ModelOverride = g.Model;
            doll.Overrides[CompanyShips.Property] = g.Look;
            doll.Overrides["S/SailTex"] = g.SailTex;
            doll.Overrides[Rendering.ShipFactory.ColorProperty] = g.Color;
            foreach (var (name, mast) in new[] { ("S/MastFront", g.MastFront), ("S/MastMiddle", g.MastMiddle), ("S/MastBack", g.MastBack) })
                if (mast > 0) doll.Overrides[name] = mast; else doll.Overrides.Remove(name);
        }

        /// <summary>A still picture of a grade: a doll that stops drawing once she stands.</summary>
        ShipDoll SmallShip(GradeOf g)
        {
            if (g.Grade < 1 || g.Grade >= _small.Length) return null;
            var doll = _small[g.Grade];
            if (doll == null)
            {
                doll = _small[g.Grade] = ShipDoll.Create(62, 52, DollAt + new Vector3(0, -100 * g.Grade, 0));
                doll.Daylight = doll.Still = true;
            }
            Dress(doll, g);
            return doll;
        }

        void Picture(RectTransform body, GradeOf g)
        {
            const float y = 152, w = 318, h = 231, foot = 24;
            UiKit.Image(body, "rim", At, y, w, h, UiStyle.White, new Color32(160, 116, 40, 255));
            var sky = TimberKit.Picture(body, "sky", At + 1, y + 1, w - 2, h - 2, "OpenVCO/Companies/sky");
            if (_doll == null)
            {
                _doll = ShipDoll.Create(w - 2, h - foot - 2, DollAt);
                _doll.Daylight = _doll.Sea = true;
                _doll.Spin = 6;
            }
            _doll.Active = true;
            Dress(_doll, g);
            var model = UiKit.Node(body, "ship", At + 1, y + 1, w - 2, h - foot - 1).gameObject.AddComponent<RawImage>();
            model.texture = _doll.Texture;
            PreviewDrag.Attach(model.gameObject, by => { if (_doll != null) _doll.Turn(by); });
            Window.Know(model);
            UiTooltip.Attach(model, () => Loc.Tr("Drag to turn the ship."));
            UiKit.Image(body, "caption", At + 1, y + h - foot, w - 2, foot - 1, UiStyle.White, new Color32(14, 20, 30, 235));
            Fit(body, At + 34, y + h - foot, w - 68, foot - 1, string.Format(Loc.Tr("Grade {0}, with company sails"), Roman[g.Grade]), Size(13), Cream, TextAnchor.MiddleCenter);
            foreach (bool left in new[] { true, false })
            {
                var arrow = TimberKit.Picture(body, left ? "btnLeft" : "btnRight", left ? At + 5 : At + w - 25, y + h - foot + 1.5f, 20, 20, "OpenVCO/Companies/turn");
                if (!left) arrow.uvRect = new Rect(1, 0, -1, 1);
                arrow.raycastTarget = true;
                var b = arrow.gameObject.AddComponent<Button>();
                b.targetGraphic = arrow;
                b.navigation = new Navigation { mode = Navigation.Mode.None };
                b.onClick.AddListener(() => _doll?.Turn(left ? -30 : 30));
                Window.Know(arrow);
            }
        }

        /// <summary>Left the company ship, or the ship one sails; right the chosen grade and what she has more.</summary>
        void Numbers(RectTransform body, GradeOf g)
        {
            const float x = 349, y = 152, w = 367, h = 231, a = 9, b = 232, c = 302, d = 358;
            var paper = UiKit.Node(body, "values", x, y, w, h);
            var now = _page.Now ?? new Values();
            var then = g.Values ?? new Values();
            bool same = _page.Owned == g.Grade;
            Fit(paper, 90, 5, b - 90, 22, now.Grade > 0 ? string.Format(Loc.Tr("Now, grade {0}"), Roman[now.Grade]) : Loc.Tr("You sail now"), Size(14), Rust, TextAnchor.MiddleRight, true);
            if (!same) Fit(paper, b + 8, 5, d - b - 8, 22, Grade(g.Grade), Size(14), Rust, TextAnchor.MiddleRight, true);
            UiKit.Image(paper, "rule", a, 28, w - 2 * a, 1, UiStyle.White, new Color32(122, 78, 30, 255));
            var rows = new (string Words, int Now, int Then, bool Main)[]
            {
                ("Hull", now.Hull, then.Hull, false), ("Sail", now.Sail, then.Sail, false), ("Loading Capacity", now.Load, then.Load, false), ("Cannons", now.Cannons, then.Cannons, false),
                ("Sailors", now.Sailors, then.Sailors, false), ("Military Equipment", now.Fight, then.Fight, _page.Company == CompanyShips.BlackPennant),
                ("Structure", now.Structure, then.Structure, _page.Company == CompanyShips.EastIndia), ("Maneuverability", now.Move, then.Move, _page.Company == CompanyShips.Astrolabe),
            };
            for (int i = 0; i < rows.Length; i++)
            {
                var r = rows[i];
                float at = 31 + i * 24;
                if (i == 5) UiKit.Image(paper, "rule", a, at - 0.5f, w - 2 * a, 1, UiStyle.White, new Color32(176, 138, 84, 255));
                Fit(paper, a + 2, at, 160, 24, Loc.Tr(r.Words), Size(14), Ink, TextAnchor.MiddleLeft, r.Main);
                Fit(paper, b - 58, at, 58, 24, N(r.Now), Size(14), Ink, TextAnchor.MiddleRight, true);
                if (same) continue;
                int more = r.Then - r.Now;
                Fit(paper, c - 62, at, 62, 24, N(r.Then), Size(14), more > 0 ? Good : more < 0 ? Bad : Ink, TextAnchor.MiddleRight, true);
                if (more != 0) Fit(paper, c + 4, at, d - c - 4, 24, (more > 0 ? "+" : "\u2013") + N(Math.Abs(more)), Size(12), more > 0 ? Good : Bad, TextAnchor.MiddleRight);
            }
            UiTooltip.Attach(Clear(paper, 0, 0, w, h), () => Loc.Tr("Repaired, without figurehead. The levels of your own ship are counted."));
            Sheet(paper, w, h);
        }

        void Needs(RectTransform body, GradeOf g)
        {
            const float y = 391, h = 103, a = 10, half = 278, from = 300, end = 682, label = 74;
            var paper = UiKit.Node(body, "needs", At, y, Wide, h);
            Heading(paper, a, half - a, Loc.Tr("What it needs"));
            Heading(paper, from, end - from, Loc.Tr("Materials, yours / needed"));
            var needs = g.Needs ?? Array.Empty<Need>();
            float pitch = Mathf.Min(19, 78f / Mathf.Max(1, needs.Length));
            for (int i = 0; i < needs.Length; i++)
            {
                var n = needs[i];
                float at = 22 + i * pitch;
                string what = n.Kind == "rank" ? string.Format(Loc.Tr("Rank {0}"), n.Want) : n.Kind == "silver" ? string.Format(Loc.Tr("Silver {0}"), N(n.Want)) : SkillName(n) + " " + n.Want;
                TimberKit.Picture(paper, "tick", a + 1, at + pitch / 2 - 6, 12, 12, n.Met ? "tick" : "cross");
                Fit(paper, a + 18, at, 142, pitch, what, Size(14), Ink, TextAnchor.MiddleLeft, true);
                Fit(paper, a + 162, at, half - a - 162, pitch, string.Format(Loc.Tr("you: {0}"), N(n.Have)), Size(12), n.Met ? Good : Bad, TextAnchor.MiddleRight);
            }
            var all = g.Materials ?? Array.Empty<Material>();
            var levels = all.Select(m => m.Level).Distinct().OrderBy(l => l).ToList();
            float each = (end - from - label) / Mathf.Max(1, levels.Count);
            for (int i = 0; i < levels.Count; i++) Fit(paper, from + label + i * each, 22, each - 3, 19, string.Format(Loc.Tr("Level {0}"), levels[i]), Size(12), Ink, TextAnchor.MiddleCenter);
            string[] kinds = { "timber", "metal" }, said = { "Timber", "Metal" };
            var counts = new List<Text>();
            for (int k = 0; k < 2; k++)
            {
                float at = 43 + k * 24;
                Fit(paper, from, at, label - 4, 22, Loc.Tr(said[k]), Size(14), Ink, TextAnchor.MiddleLeft, true);
                for (int i = 0; i < levels.Count; i++)
                {
                    var m = all.FirstOrDefault(q => q.Kind == kinds[k] && q.Level == levels[i]);
                    if (m == null) continue;
                    bool met = m.Have >= m.Want;
                    float x = from + label + i * each;
                    var t = Fit(paper, x + 13, at, each - 16, 22, N(m.Have) + " / " + N(m.Want), Size(13), met ? Good : Bad, TextAnchor.MiddleCenter, true);
                    counts.Add(t);
                    UiTooltip.Attach(Clear(paper, x, at, each - 2, 22), () => Where(m));
                }
            }
            // all counts in letters of one size, each with its mark beside it
            foreach (var t in counts) t.fontSize = counts.Min(c => c.fontSize);
            foreach (var t in counts)
            {
                var r = t.rectTransform;
                float wide = Mathf.Min(each - 16, t.preferredWidth);
                TimberKit.Picture(paper, "tick", r.anchoredPosition.x + (each - 16 - wide) / 2 - 13, -r.anchoredPosition.y + 5, 11, 11, t.color.g > t.color.r ? "tick" : "cross");
            }
            Sheet(paper, Wide, h);
        }

        static string Where(Material m)
        {
            var tip = new StringBuilder("<color=" + UiTooltip.Yellow + ">").Append(Loc.Tr(UiText.Get(m.Item))).Append("</color>");
            foreach (var (words, n) in new[] { ("In the bag", m.Bag), ("In the hold", m.Hold), ("In the warehouse", m.Warehouse), ("In the account storage", m.Account) })
                tip.Append('\n').Append(Loc.Tr(words)).Append(": ").Append(N(n));
            return tip.ToString();
        }

        void Foot(RectTransform body, GradeOf g)
        {
            const float y = 499, x = 440, w = 276;
            bool can = g.State == "buy" || g.State == "upgrade", button = g.State != "top";
            float wide = (button ? x - At - 14 : Wide) - 3;
            Fit(body, At + 3, y, wide, 17, _notice ?? Line(g), Size(13), _notice == null ? Cream : _noticeGood ? Yours : Refusal, TextAnchor.MiddleLeft);
            string yard = Loc.Tr("Repairs, cannons, ammunition: Shipyard Master in the port.");
            var way = Fit(body, At + 3, y + 17, wide, 16, yard, Size(12), Pale, TextAnchor.MiddleLeft);
            if (_page.Yard != null && _page.Yard.Scene > 0)
            {
                var hit = Clear(body, At + 3, y + 17, Mathf.Min(wide, way.preferredWidth), 16);
                var b = hit.gameObject.AddComponent<Button>();
                b.transition = Selectable.Transition.None;
                b.navigation = new Navigation { mode = Navigation.Mode.None };
                b.onClick.AddListener(Way);
                UiTooltip.Attach(hit, () => Loc.Tr("Click: walk there"));
            }
            if (button)
            {
                Action go = can ? () => Ask(true) : (Action)null;
                var plank = Board(body, "btnTake", x, y, w, 34, "half");
                var words = Fit(plank.Words, 8, 0, w - 16, 34, Button(g.State, g.Missing, g.Have, g.Want, _page, g), Size(16), Cream, TextAnchor.MiddleCenter, true);
                plank.Lay(words, null, go);
                plank.Answer.Off = !can;
                if (can) _keys.Add(plank.Answer, go);
                Window.Know(plank.Face);
            }
            Keys(body, W, H - 36, "1-5 grade", "Page Up/Down turn the ship", "Arrows, Enter", "Esc close");
        }

        void Way()
        {
            var yard = _page.Yard;
            Client?.Command("CompanyShip close");
            Hide();
            var npc = yard.Npc != 0 ? Client?.World.Find(yard.Npc) : null;
            NpcFinderController.Instance.TravelToContact(yard.Npc, npc != null ? npc.Shown : Loc.Tr("Shipyard Master"), yard.Scene, yard.X, yard.Z);
        }

        void Keys(RectTransform body, float width, float y, params string[] all)
        {
            float x = At + 3;
            foreach (string words in all)
            {
                var t = Write(body, x, y, 200, 15, Loc.Tr(words), 11, Pale, TextAnchor.MiddleLeft, false, "keys");
                Outlined(t);
                x += t.preferredWidth + 14;
            }
            var size = Write(body, width - At - 123, y, 120, 15, Loc.Tr(Large ? "Smaller text" : "Larger text"), 11, Pale, TextAnchor.MiddleRight, false, "btnTextSize");
            Outlined(size);
            size.raycastTarget = true;
            var b = size.gameObject.AddComponent<Button>();
            b.targetGraphic = size;
            b.navigation = new Navigation { mode = Navigation.Mode.None };
            b.onClick.AddListener(() =>
            {
                var cfg = ClientConfig.Current;
                cfg.ConversationTextSize = Large ? 0 : 1;
                cfg.Save();
                Refresh();
            });
        }

        // ---- the question -----------------------------------------------------------------------------------------------

        void Question(RectTransform body)
        {
            var g = Chosen;
            var now = _page.Now ?? new Values();
            bool first = _page.Owned == 0;
            const float x = 24, w = AskW - 2 * x, pad = 12, left = 104;
            float pitch = Large ? 21 : 18, y = 8;
            int size = Size(14);
            var paper = UiKit.Node(body, "paper", x, Inner + 48, w, 10);
            string intro = first ? string.Format(Loc.Tr("A new ship of the company, grade {0}. She waits in the dock of {1}."), Roman[g.Grade], _page.City)
                : string.Format(Loc.Tr("Your grade {0} ship \"{1}\" is replaced by the grade {2} ship. You will not have both."), Roman[_page.Owned], _page.ShipName, Roman[g.Grade]);
            y = Wrapped(paper, pad, y, w - 2 * pad, intro, size + 1, pitch + 1, Ink, true) + 5;
            void Row(string head, string words)
            {
                Fit(paper, pad, y, left - 6, pitch, Loc.Tr(head), size, Rust, TextAnchor.MiddleLeft, true);
                y = Wrapped(paper, pad + left, y, w - 2 * pad - left, words, size, pitch, Ink) + 4;
            }
            var to = g.Values ?? new Values();
            var three = new[] { ("Military Equipment", now.Fight, to.Fight), ("Structure", now.Structure, to.Structure), ("Maneuverability", now.Move, to.Move) };
            if (!first)
            {
                var keeps = three.Where(t => t.Item2 == t.Item3).Select(t => Loc.Tr(t.Item1) + " " + t.Item2);
                Row("She keeps", string.Join(", ", new[] { Loc.Tr("name, sailors, cannons, figurehead") }.Concat(keeps)));
                var gains = three.Where(t => t.Item2 != t.Item3).Select(t => string.Format(Loc.Tr("{0} {1} becomes {2}"), Loc.Tr(t.Item1), t.Item2, t.Item3));
                Row("She gains", string.Join("; ", gains.Concat(new[] { Loc.Tr("hull and sails are repaired"), Loc.Tr("new company sails") })));
            }
            else if (!string.IsNullOrEmpty(g.NewName)) Row("Her name", g.NewName);
            long silver = (g.Needs ?? Array.Empty<Need>()).Where(n => n.Kind == "silver").Sum(n => n.Want), pieces = (g.Materials ?? Array.Empty<Material>()).Sum(m => m.Want);
            var take = g.Take ?? new Places();
            var from = new[] { ("{0} from the bag", take.Bag), ("{0} from the hold", take.Hold), ("{0} from the warehouse", take.Warehouse), ("{0} from the account storage", take.Account) }
                .Where(p => p.Item2 > 0).Select(p => string.Format(Loc.Tr(p.Item1), N(p.Item2))).ToArray();
            Row("You pay", string.Format(Loc.Tr("{0} silver and {1} pieces of timber and metal"), N(silver), N(pieces)) + (from.Length > 0 ? ": " + string.Join(", ", from) : ""));
            string main = _page.Company == CompanyShips.EastIndia ? "Structure" : _page.Company == CompanyShips.Astrolabe ? "Maneuverability" : "Military Equipment";
            Row("Note", (g.ExpLost > 0 ? string.Format(Loc.Tr("{0} starts its next level anew: {1} experience is lost."), Loc.Tr(main), N(g.ExpLost)) + " " : "") + (_page.Fitted ? Loc.Tr("The masts and helm fitted to her are lost.") + " " : "") + Loc.Tr("This cannot be undone."));
            y = Mathf.Max(y + 4, 150);
            paper.sizeDelta = new Vector2(w, y);
            Sheet(paper, w, y);

            float under = Inner + 48 + y + 8, high = under + 34 + 22 + Inner;
            float each = (w - 6) / 2;
            (string Words, Action Go)[] acts = { (string.Format(Loc.Tr(first ? "Buy grade {0}" : "Upgrade to grade {0}"), Roman[g.Grade]), Buy), (Loc.Tr("Not now"), () => Ask(false)) };
            for (int i = 0; i < 2; i++)
            {
                var go = acts[i].Go;
                var plank = Board(body, "answer" + (i + 1), x + i * (each + 6), under, each, 34, "half");
                var plate = TimberKit.Picture(plank.Words, "plate", 7, 5, 24, 24, "plate");
                var number = Write(plank.Words, 7, 5, 24, 24, (i + 1).ToString(CultureInfo.InvariantCulture), 14, Gilt, TextAnchor.MiddleCenter, true);
                var words = Fit(plank.Words, 40, 0, each - 50, 34, acts[i].Words, Size(16), Cream, TextAnchor.MiddleLeft);
                plank.Answer.Set(plank.Face, plate, plank.Words, words, null, number, "half", false, false);
                plank.Answer.Hover = on => plank.Answer.Lit = on;
                plank.Answer.Go = go;
                _keys.Add(plank.Answer, go);
                Window.Know(plank.Face);
            }
            Ground(body, AskW, high);
            var (colour, _) = Look();
            var title = Write(body, x, Inner + 8, w - 34, 30, string.Format(Loc.Tr(first ? "Buy grade {0}?" : "Upgrade to grade {0}?"), Roman[g.Grade]), 20, Color.white, TextAnchor.MiddleCenter, true, "lblTitle", heading: true);
            Smaller(title, w - 34, 13);
            title.gameObject.AddComponent<TextGradient>();
            Outlined(title);
            UiKit.Image(body, "company", x, Inner + 40, w, 3, UiStyle.White, colour);
            Keys(body, AskW, high - Inner - 19, "1-2 answer", "Arrows, Enter", "Esc back");
            Timber(body, AskW, high);
            TimberKit.Close(body, AskW, Dismiss, "Back");
            var rt = (RectTransform)Window.transform;
            Centre(rt, AskW, high);
            UiDragHandle.Clamp(rt);
            _keys.Light(1); // "Not now", so that a second Enter buys nothing
        }

        // ---- small things -----------------------------------------------------------------------------------------------

        /// <summary>Words in a box: smaller letters first, then a second line, never cut.</summary>
        static Text Fit(RectTransform p, float x, float y, float w, float h, string words, int size, Color colour, TextAnchor side, bool bold = false)
        {
            var t = Write(p, x, y, w, h, words ?? "", size, colour, side, bold);
            Smaller(t, w, 10);
            if (t.preferredWidth > w + 1)
            {
                t.horizontalOverflow = HorizontalWrapMode.Wrap;
                t.lineSpacing = 0.8f;
            }
            if (colour.grayscale > 0.45f) Outlined(t);
            return t;
        }

        static void Heading(RectTransform p, float x, float w, string words)
        {
            var t = Write(p, x, 3, w, 18, words, Size(14), Rust, TextAnchor.MiddleCenter, true, "section", heading: true);
            Smaller(t, w - 30, 10);
            float side = (w - Mathf.Min(w - 30, t.preferredWidth)) / 2 - 8;
            foreach (float at in new[] { x, x + w - side }) UiKit.Image(p, "rule", at, 12, side, 1, UiStyle.White, new Color32(125, 78, 26, 255));
        }

        /// <summary>A clear face that takes the pointer.</summary>
        Image Clear(RectTransform p, float x, float y, float w, float h)
        {
            var face = UiKit.Image(p, "hit", x, y, w, h, UiStyle.White, new Color(0, 0, 0, 0), true);
            Window.Know(face);
            return face;
        }
    }
}

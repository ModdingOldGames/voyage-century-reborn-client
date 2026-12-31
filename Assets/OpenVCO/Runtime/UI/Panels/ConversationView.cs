using System;
using System.Collections.Generic;
using System.Linq;
using OpenVCO.Core;
using OpenVCO.Game;
using OpenVCO.Protocol;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using static OpenVCO.UI.TimberKit;

namespace OpenVCO.UI
{
    /// <summary>
    /// The conversation window (server docs/design/conversation-window.md): a sheet of parchment in a frame of ship's timber
    /// beside the NPC. It draws the NPC dialogue message, and with the server's page to it ("NpcPage", <see cref="Page"/>)
    /// also the task, its reward with pictures, what is asked for and what to expect of each answer. Without a page the lines
    /// and answers of the message are enough. <see cref="NpcDialogPanel"/> owns the conversation and shows this window or the
    /// classic one. The timber, parchment and boards are our own pictures (tools/conversation-art); the portrait, its frame
    /// and the item pictures come from the player's 0.70 install.
    /// </summary>
    public sealed class ConversationView
    {
#pragma warning disable 0649 // Filled by JsonUtility from the server's page
        [Serializable] internal sealed class Fact { public string Label, Value; }
        [Serializable] internal sealed class Need { public string Text; public long Have, Want; public bool Met; }
        [Serializable] internal sealed class Property { public string K, S; public double N; }
        [Serializable] internal sealed class Article { public string Item; public int Amount; public bool Choice; public string Suits; public Property[] Props; }
        [Serializable] internal sealed class Answer { public int Number; public string Mark, Note, Why, Text; }
        [Serializable]
        internal sealed class Page
        {
            public int Serial, Npc, Back;
            public bool Here; // belongs to the place the player stands at, not to the NPC beside him
            public string Kind, Heading, Speech, FactsTitle, Warning;
            public QuestLogPanel.Mission Quest;
            public Fact[] Facts;
            public Need[] Needs;
            public string[] Rewards, Notes;
            public Article[] Articles;
            public Answer[] Answers;
        }
#pragma warning restore 0649

        public const float W = 496, MaxH = 576, X = 180, Y = 110;
        const float PaperX = 22, PaperW = 452, Pad = 13, RowX = 19, RowW = 458, ChatTop = 592, HalfW = 226, Foot = 19, Bar = 13, ApartH = 13;
        static readonly Color Ink = new Color32(43, 28, 14, 255), Title = new Color32(74, 29, 10, 255), Section = new Color32(109, 50, 8, 255),
            LinkInk = new Color32(23, 74, 102, 255), Met = new Color32(32, 84, 44, 255), Missing = new Color32(138, 28, 20, 255),
            Cream = new Color32(246, 230, 187, 255), CreamLit = new Color32(255, 246, 216, 255), CreamDown = new Color32(233, 207, 144, 255), Grey = new Color32(176, 172, 160, 255),
            Note = new Color32(220, 203, 156, 255), MarkGold = new Color32(255, 225, 30, 255), FootInk = new Color32(238, 224, 186, 255);

        sealed class Row
        {
            public string Text = "", Note = "", Mark = "", Why = "";
            public Action Go;
            public Article Article;
            public bool Chosen, Half;
            /// <summary>Set apart from the rows above it: the button under a list of things to choose from.</summary>
            public bool Apart;
            public AnswerBoard Board;
            public bool Off => !string.IsNullOrEmpty(Why);
            /// <summary>What stands at the right end, what stands under the words, and how high that makes the row (Fit).</summary>
            public string Beside = "", Below = "";
            public float Room, TextH, BelowH, H;
        }

        readonly NpcDialogPanel _panel;
        readonly RectTransform _root;
        RectTransform _body;
        ScrollRect _scroll;
        List<Row> _rows = new List<Row>();
        NpcDialogueMessage _message;
        Page _page;
        string _article;
        int _lit = -1;
        float _shownAt, _busyUntil, _top = float.NaN;

        ConversationView(NpcDialogPanel panel, RectTransform root) { _panel = panel; _root = root; }

        internal static VcoWindow Build(NpcDialogPanel panel, out ConversationView view)
        {
            var w = UiKit.Panel("conversation", "", W, MaxH, X, Y, false);
            foreach (Transform child in w.transform) child.gameObject.SetActive(false);
            // clicks on the window are not clicks on the world behind it
            UiKit.Paint(w.gameObject, UiStyle.White, new Color(0, 0, 0, 0.001f), true);
            view = new ConversationView(panel, (RectTransform)w.transform);
            return w;
        }

        static bool Large => ClientConfig.Current.ConversationTextSize > 0;
        static int Size => Large ? 19 : 16;
        static float Pitch => Large ? 27 : 23;

        /// <summary>Shows a page; the server's page may be null (then the message alone is drawn).</summary>
        internal void Open(NpcDialogueMessage message, Page page)
        {
            if (!ReferenceEquals(message, _message))
            {
                _lit = -1;
                _article = null;
                _shownAt = Time.unscaledTime;
                _busyUntil = 0;
            }
            _message = message;
            _page = page;
            Draw();
        }

        // ---- the page ---------------------------------------------------------------------------------------------------------

        void Draw()
        {
            float at = _scroll != null && _lit >= 0 ? _scroll.verticalNormalizedPosition : 1f;
            if (_body != null) { _body.gameObject.SetActive(false); UnityEngine.Object.Destroy(_body.gameObject); }
            _scroll = null;
            _body = UiKit.Stretch(_root, "body");
            _rows = Rows();

            // the paper: heading, what he says, then what belongs to it; measured first, because the window is as high as its text
            var paper = UiKit.Node(_body, "paper", PaperX, Inner + Head, PaperW, 10);
            float width = PaperW - 2 * Pad, y = 6;
            string heading = _page != null ? _page.Heading : "";
            if (!string.IsNullOrEmpty(heading)) y = Wrapped(paper, Pad, y, width, heading, Large ? 21 : 18, Large ? 25 : 22, Title, true, "heading") + 5;
            float top = y;
            var speech = UiKit.Node(paper, "speech", Pad, top, width, 10);
            float said = Speech(speech, width);
            var rest = UiKit.Node(paper, "rest", Pad, top + said, width, 10);
            float more = Rest(rest, width);

            float answers = Measure(_rows, false);
            // so many answers that hardly a line of the speech is left: what may come of them goes into the hover text
            if (2 * Inner + Head + 6 + answers + Foot + top + 7 + 4 * Pitch > MaxH) answers = Measure(_rows, true);
            float around = 2 * Inner + Head + 6 + answers + Foot;
            float room = MaxH - around - top - 7;
            float seen = said;
            if (said + more > Mathf.Max(room, 3 * Pitch))
            {
                // too long: the words scroll and the task stays in sight; when that alone is too much, both scroll. They get
                // a little narrower, or the longest lines would touch the scroll bar
                speech.gameObject.SetActive(false);
                UnityEngine.Object.Destroy(speech.gameObject);
                speech = UiKit.Node(paper, "speech", Pad, top, width, 10);
                said = Speech(speech, width - 9);
                bool all = room - more < 3 * Pitch;
                if (all)
                {
                    rest.SetParent(speech, false);
                    rest.anchoredPosition = new Vector2(0, -said);
                    said += more;
                    more = 0;
                }
                seen = Mathf.Max(3, Mathf.Floor((room - more) / Pitch)) * Pitch;
                Scroll(paper, speech, top, width, said, seen, at);
                if (!all) rest.anchoredPosition = new Vector2(Pad, -(top + seen));
            }
            float paperH = top + seen + more + 7;
            float height = around + paperH;
            if (height < 240) { paperH += 240 - height; height = 240; } // the carved corners need their place
            paper.sizeDelta = new Vector2(PaperW, paperH);
            Sheet(paper, PaperW, paperH);
            _root.sizeDelta = new Vector2(W, height);

            Frame(_body, W, height, _panel.Speaker, _panel.Place);
            Answers(Inner + Head + paperH + 6);
            Footer(height - Inner - Foot);
            Timber(_body, W, height);
            // the X says goodbye, as the last answer does
            Close(_body, W, _panel.Leave, "Goodbye");
            // a high window rises, so that it ends above the chat; one the player has moved stays where he put it
            if (float.IsNaN(_top)) _top = _root.anchoredPosition.y;
            if (Mathf.Abs(_root.anchoredPosition.y - _top) < 0.5f && Mathf.Abs(_root.anchoredPosition.x - X) < 0.5f)
            {
                _top = _panel.StoreOpen ? -24f : -Mathf.Clamp(ChatTop - height, 24f, Y);
                _root.anchoredPosition = new Vector2(_root.anchoredPosition.x, _top);
            }
            UiDragHandle.Clamp(_root);
            _panel.StoreUnder(_root);
        }

        float Speech(RectTransform p, float width)
        {
            string text = _page != null ? _page.Speech ?? "" : string.Join("\n", _message.Entries.Where(e => e.Type == DialogueEntry.Text).Select(e => e.Text ?? ""));
            float y = 0;
            var links = Links();
            foreach (string part in text.Replace("\r", "").Split('\n'))
            {
                if (part.Trim().Length == 0) continue;
                if (y > 0) y += 5;
                y = links.Count == 0 ? Wrapped(p, 0, y, width, part.Trim(), Size, Pitch, Ink) : Flow(p, y, width, part.Trim(), links);
            }
            return y;
        }

        float Rest(RectTransform p, float width)
        {
            if (_page == null) return 0;
            float y = 0;
            var links = Links();
            if ((_page.Facts?.Length ?? 0) > 0)
            {
                y = Heading(p, y, width, _page.FactsTitle);
                // two columns of values
                for (int i = 0; i < _page.Facts.Length; i++)
                {
                    float x = i % 2 == 0 ? 0 : width / 2 + 6, w = width / 2 - 6;
                    var label = Write(p, x, y, w, Pitch, _page.Facts[i].Label, Size - 1, Ink, TextAnchor.MiddleLeft);
                    Smaller(Write(p, x, y, w, Pitch, _page.Facts[i].Value, Size - 1, Title, TextAnchor.MiddleRight, true), w - label.preferredWidth - 8, 10);
                    if (i % 2 == 1 || i == _page.Facts.Length - 1) y += Pitch;
                }
            }
            var q = _page.Quest;
            if (q != null && !string.IsNullOrEmpty(q.Objective))
            {
                y = Heading(p, y, width, Loc.Tr(_page.Kind == "accepted" ? "Task accepted" : "Task"));
                y = Flow(p, y, width, q.Objective, links);
                foreach (string step in q.Steps ?? Array.Empty<string>()) y = Flow(p, y, width, "\u2022 " + step, links);
                if (_page.Kind == "running")
                    y = q.Ready ? Wrapped(p, 0, y, width, Loc.Tr("Done. Your reward is waiting."), Size - 1, Pitch, Met, true)
                        : q.Goal > 1 ? Wrapped(p, 0, y, width, string.Format(Loc.Tr("Progress: {0} of {1}"), q.Amount, q.Goal), Size - 1, Pitch, Ink, true) : y;
            }
            foreach (var need in _page.Needs ?? Array.Empty<Need>())
            {
                Tick(p, 0, y + Pitch / 2 - 7, need.Met);
                y = Wrapped(p, 20, y, width - 20, need.Text + "  " + (need.Met ? Loc.Tr("met") : string.Format(Loc.Tr("missing {0}"), need.Want - need.Have)), Size - 1, Pitch, need.Met ? Met : Missing, true);
            }
            var fixedOnes = (_page.Articles ?? Array.Empty<Article>()).Where(a => !a.Choice).ToArray();
            var choice = (_page.Articles ?? Array.Empty<Article>()).Where(a => a.Choice).ToArray();
            string[] pay = _page.Rewards ?? Array.Empty<string>();
            if (pay.Length + fixedOnes.Length + choice.Length > 0)
            {
                y = Heading(p, y, width, Loc.Tr(_page.Kind == "done" ? "You receive" : "Reward"));
                if (pay.Length > 0) y = Wrapped(p, 0, y, width, string.Join("  \u00b7  ", pay), Size - 1, Pitch - 2, Ink) + 2;
                y = Goods(p, y, width, fixedOnes);
                if (choice.Length > 0)
                {
                    y = Wrapped(p, 0, y, width, Loc.Tr(_page.Kind == "reward" ? "Choose one of these:" : "and one of these, as you choose:"), Size - 1, Pitch, Title, true);
                    if (_page.Kind != "reward") y = Goods(p, y, width, choice);
                }
            }
            foreach (string note in _page.Notes ?? Array.Empty<string>()) y = Wrapped(p, 0, y + 2, width, note, Size - 2, Pitch - 3, Section);
            if (!string.IsNullOrEmpty(_page.Warning)) y = Wrapped(p, 0, y + 2, width, _page.Warning, Size - 1, Pitch, Missing, true);
            return y;
        }

        /// <summary>Articles with their pictures: the names beside them while there are few, else the pictures in rows.</summary>
        float Goods(RectTransform p, float y, float width, Article[] articles)
        {
            if (articles.Length == 0) return y;
            if (articles.Length > 4)
            {
                int across = Mathf.FloorToInt((width + 4) / 40);
                for (int i = 0; i < articles.Length; i++) Icon(p, i % across * 40, y + 2 + i / across * 40, 36, articles[i], true);
                return y + (articles.Length + across - 1) / across * 40 + 2;
            }
            foreach (var a in articles)
            {
                Icon(p, 1, y + 2, 34, a, false);
                float h = Wrapped(p, 45, y, width - 45, NameOf(a), Size - 1, Pitch - 4, Ink, true) - y;
                var name = (RectTransform)p.GetChild(p.childCount - 1);
                if (h < 38) name.anchoredPosition -= new Vector2(0, (38 - h) / 2);
                y += Mathf.Max(38, h) + 2;
            }
            return y;
        }

        static string NameOf(Article a) => (a.Amount > 1 ? a.Amount + " \u00d7 " : "") + Loc.Tr(UiText.Get(a.Item));

        static Dictionary<string, object> Bag(Article a)
        {
            var d = new Dictionary<string, object>();
            foreach (var p in a.Props ?? Array.Empty<Property>())
                d[p.K] = !string.IsNullOrEmpty(p.S) ? p.S : Math.Abs(p.N - Math.Round(p.N)) < 1e-6 && Math.Abs(p.N) < int.MaxValue ? (object)(int)Math.Round(p.N) : (float)p.N;
            return d;
        }

        void Icon(RectTransform p, float x, float y, float size, Article a, bool amount)
        {
            var bag = Bag(a);
            UiKit.Image(p, "rim", x - 1, y - 1, size + 2, size + 2, UiStyle.White, new Color32(26, 13, 4, 255));
            var brass = UiKit.Image(p, "article", x, y, size, size, UiStyle.White, new Color32(160, 116, 40, 255), true);
            UiKit.Image(brass.transform, "well", 2, 2, size - 4, size - 4, UiStyle.White, new Color32(44, 30, 18, 255));
            var pic = UiData.ItemIcon(bag);
            if (pic != null) UiKit.Image(brass.transform, "icon", 2, 2, size - 4, size - 4, pic);
            if (amount && a.Amount > 1) Outlined(Write(brass.rectTransform, 2, size - 16, size - 5, 14, a.Amount.ToString(), 12, Cream, TextAnchor.LowerRight, true));
            UiTooltip.Attach(brass, () => UiText.ItemTooltip(bag));
        }

        void Tick(RectTransform p, float x, float y, bool met) => Picture(p, "tick", x, y, 14, 14, met ? "tick" : "cross");

        float Heading(RectTransform p, float y, float width, string words)
        {
            y += 4;
            var t = Write(p, 0, y, width, 18, words, Large ? 16 : 14, Section, TextAnchor.MiddleCenter, true, "section", heading: true);
            float side = (width - Mathf.Min(width - 40, t.preferredWidth)) / 2 - 9;
            foreach (float x in new[] { 0f, width - side }) UiKit.Image(p, "rule", x, y + 9, side, 1, UiStyle.White, new Color32(125, 78, 26, 255));
            return y + 19;
        }

        /// <summary>The names the page knows, as links into the Codex. The talk stays open beside it.</summary>
        Dictionary<string, LinkedText.Link> Links()
        {
            var links = new Dictionary<string, LinkedText.Link>(StringComparer.OrdinalIgnoreCase);
            var q = _page?.Quest;
            if (q == null) return links;
            foreach (var n in q.Contacts ?? Array.Empty<QuestLogPanel.Contact>())
            {
                if (string.IsNullOrEmpty(n.Name) || n.Id == _message.ObjectId) continue;
                var link = new LinkedText.Link { Id = "Contact" + n.Id, Colour = LinkInk, Tip = Loc.Tr("Look up in the Codex"), Go = () => _panel.Ui.Panel<CodexPanel>().Open("npc", n.Id.ToString()) };
                links[QuestLogPanel.Said(n)] = link;
                if (!Loc.IsEnglish && !string.IsNullOrEmpty(n.PersonalName)) links[n.PersonalName] = link;
            }
            foreach (var h in q.Hunts ?? Array.Empty<QuestLogPanel.Hunt>())
            {
                if (string.IsNullOrWhiteSpace(h.Name)) continue;
                var link = new LinkedText.Link { Id = "Hunt" + q.Id, Colour = LinkInk, Tip = Loc.Tr("Look up in the Codex"), Go = () => _panel.Ui.Panel<CodexPanel>().Find(h.Name) };
                links[h.Name] = link;
                if (!h.Name.EndsWith("s", StringComparison.OrdinalIgnoreCase)) links[h.Name + "s"] = link;
            }
            return links;
        }

        float Flow(RectTransform p, float y, float width, string text, Dictionary<string, LinkedText.Link> links)
            => LinkedText.Lay(p, 0, y, width, Pitch, text, links, Ink, Size * 0.26f,
                (parent, x, ly, w, h, words, colour) => Write(parent, x, ly, w, h, words, Size, colour, TextAnchor.MiddleLeft),
                (label, link, length) =>
                {
                    UiKit.Image(label.transform, "underline", 0, Pitch - 3, length, 1, UiStyle.White, link.Colour);
                    label.raycastTarget = true;
                    var b = label.gameObject.AddComponent<Button>();
                    b.targetGraphic = label;
                    b.navigation = new Navigation { mode = Navigation.Mode.None };
                    b.onClick.AddListener(() => link.Go());
                    UiTooltip.Attach(label, link.Tip);
                });

        void Scroll(RectTransform paper, RectTransform words, float top, float width, float full, float seen, float at)
        {
            var view = UiKit.Node(paper, "view", Pad, top, width + Pad - 5, seen);
            UiKit.Paint(view.gameObject, UiStyle.White, new Color(0, 0, 0, 0.001f), true);
            view.gameObject.AddComponent<RectMask2D>();
            words.SetParent(view, false);
            words.anchoredPosition = Vector2.zero;
            words.sizeDelta = new Vector2(width, full);
            // the bar takes some of the margin, so the words keep their width
            var track = Picture(paper, "track", PaperW - Bar - 1, top, Bar, seen, "track");
            track.uvRect = new Rect(0, 0, 1, seen / 96f);
            track.raycastTarget = true;
            var slide = UiKit.Stretch(track.transform, "slide", 0, 2, 0, 2);
            var handle = UiKit.Image(slide, "handle", 0, 0, 0, 0, UiStyle.White, new Color32(176, 128, 48, 255), true);
            handle.rectTransform.offsetMin = new Vector2(2, 0);
            handle.rectTransform.offsetMax = new Vector2(-2, 0);
            var bar = track.gameObject.AddComponent<Scrollbar>();
            bar.handleRect = handle.rectTransform;
            bar.targetGraphic = handle;
            bar.direction = Scrollbar.Direction.BottomToTop;
            bar.navigation = new Navigation { mode = Navigation.Mode.None };
            _scroll = view.gameObject.AddComponent<ScrollRect>();
            _scroll.viewport = view;
            _scroll.content = words;
            _scroll.horizontal = false;
            _scroll.movementType = ScrollRect.MovementType.Clamped;
            _scroll.inertia = false;
            _scroll.scrollSensitivity = Pitch * 2;
            _scroll.verticalScrollbar = bar;
            // the last line fades while there is more below
            var fade = Picture(paper, "more", Pad, top + seen - 22, width, 22, "fade");
            _scroll.onValueChanged.AddListener(_ => { if (fade != null) fade.enabled = _scroll != null && _scroll.verticalNormalizedPosition > 0.02f; });
            Canvas.ForceUpdateCanvases();
            _scroll.verticalNormalizedPosition = at;
        }

        // ---- frame ----------------------------------------------------------------------------------------------------------------

        void Footer(float y)
        {
            bool first = _page != null && _page.Back == 0;
            Outlined(Write(_body, Inner + 12, y + 1, 300, 16, Loc.Tr("1-9 choose") + "     " + Loc.Tr("Arrows, Enter") + "     " + (first ? Loc.Tr("Esc goodbye") : Loc.Tr("Esc back")), 12, FootInk, TextAnchor.MiddleLeft, false, "keys"));
            var size = Write(_body, W - Inner - 152, y + 1, 140, 16, Loc.Tr(Large ? "Smaller text" : "Larger text"), 12, FootInk, TextAnchor.MiddleRight, false, "btnTextSize");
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
                Draw();
            });
        }

        // ---- answers ---------------------------------------------------------------------------------------------------------------

        List<Row> Rows()
        {
            var rows = new List<Row>();
            if (_page != null && _page.Kind == "reward")
            {
                foreach (var a in (_page.Articles ?? Array.Empty<Article>()).Where(a => a.Choice))
                    rows.Add(new Row
                    {
                        Text = NameOf(a), Article = a, Chosen = a.Item == _article, Note = a.Suits ?? "",
                        Go = () => { _article = a.Item; Audio.VcoAudio.Click("SE3027"); Draw(); },
                    });
                rows.Add(new Row
                {
                    Text = _article == null ? Loc.Tr("Take the chosen article") : string.Format(Loc.Tr("Take the {0}"), Loc.Tr(UiText.Get(_article))), Why = _article == null ? Loc.Tr("choose an article first") : "", Apart = true,
                    Go = () => Once(() => _panel.Command("Talk reward " + _page.Serial + " " + (_page.Quest?.Id ?? 0) + " " + _article)),
                });
            }
            if (_page != null && (_page.Kind == "accepted" || _page.Kind == "running") && _panel.WayTo(_page.Quest) is { } way)
                rows.Add(new Row { Text = Loc.Tr("Take me there"), Note = way.Name, Go = way.Go });
            foreach (var e in _message.Entries)
            {
                if (e.Type == DialogueEntry.Text) continue;
                int number = e.Number;
                var told = _page?.Answers?.FirstOrDefault(a => a.Number == number);
                rows.Add(new Row
                {
                    Text = !string.IsNullOrEmpty(told?.Text) ? told.Text : e.Text ?? "", Note = told?.Note ?? "", Mark = told?.Mark ?? "", Why = told?.Why ?? "",
                    Go = () => Once(() => _panel.Choose(_message.ObjectId, number)),
                });
            }
            // a page without any answer still has a way out
            if (rows.Count == 0) rows.Add(new Row { Text = Loc.Tr("Goodbye"), Go = _panel.Leave });
            return rows;
        }

        /// <summary>An answer is given once: until the next page (or a moment, when no page follows) further ones do not count.</summary>
        void Once(Action go)
        {
            if (Time.unscaledTime < _busyUntil) return;
            _busyUntil = Time.unscaledTime + 0.6f;
            go();
        }

        static float RowSize => Large ? 18 : 16;

        float Measure(List<Row> rows, bool tight)
        {
            // accept and refuse stand side by side, and so do many articles, when their words fit
            bool pair = _page != null && _page.Kind == "offer" && rows.Count == 2;
            int articles = rows.Count(r => r.Article != null);
            foreach (var r in rows) r.Half = pair || r.Article != null && articles > 4;
            if (pair && rows.Any(r => Wide(r.Text) > HalfW - 56)) foreach (var r in rows) r.Half = false;
            foreach (var r in rows) Fit(r, tight);
            float y = 0;
            for (int i = 0; i < rows.Count; i++)
            {
                if (rows[i].Apart && i > 0) y += ApartH;
                if (rows[i].Half && i + 1 < rows.Count && rows[i + 1].Half) i++;
                y += rows[i].H + 2;
            }
            return y;
        }

        Text _ruler;
        float Wide(string words)
        {
            Ruler((int)RowSize);
            _ruler.text = words;
            float wide = _ruler.preferredWidth;
            _ruler.text = "";
            return wide;
        }

        void Ruler(int size)
        {
            if (_ruler == null) _ruler = Write(_root, 0, 0, 10, 10, "", size, Color.clear, TextAnchor.UpperLeft, false, "ruler");
            _ruler.fontSize = size;
            _ruler.font = Face(false);
        }

        /// <summary>How many lines the words take in this width, line breaks of their own included.</summary>
        int Lines(string words, int size, float width)
        {
            Ruler(size);
            var set = _ruler.GetGenerationSettings(new Vector2(width - 2, 0));
            set.horizontalOverflow = HorizontalWrapMode.Wrap;
            set.verticalOverflow = VerticalWrapMode.Overflow;
            var gen = _ruler.cachedTextGeneratorForLayout;
            gen.Populate(words.Length == 0 ? " " : words, set);
            return Mathf.Max(1, gen.lineCount);
        }

        const float BesideMost = 190;
        static int BelowSize => Large ? 14 : 13;
        static float RowPitch => Large ? 21 : 19;
        static float BelowPitch => Large ? 18 : 16;

        /// <summary>Divides a row: a short note (the odds, a price) stands at its right end in one line; a longer one and every further
        /// line of a note stand under the answer over its whole width. The row is as high as both need. Tight: what stands under it
        /// is only said in the hover text, except the odds.</summary>
        void Fit(Row r, bool tight)
        {
            string note = Unbroken(r.Off ? r.Why : r.Note);
            r.Beside = note; r.Below = "";
            if (r.Half) { r.H = Under(r) ? 54 : 36; r.Room = WordRoom(r); return; }
            int cut = note.IndexOf('\n');
            string first = cut < 0 ? note : note.Substring(0, cut), more = cut < 0 ? "" : note.Substring(cut + 1);
            if (Wide(first) * 14f / RowSize > BesideMost) { more = more.Length > 0 && !tight ? first + "\n" + more : first; first = ""; }
            else if (tight) more = "";
            r.Beside = first; r.Below = more;
            r.Room = WordRoom(r);
            int lines = Lines(Unbroken(r.Text), (int)RowSize, r.Room);
            r.TextH = lines * RowPitch;
            r.BelowH = more.Length == 0 ? 0 : Lines(more, BelowSize, BelowRoom(r)) * BelowPitch + 1;
            r.H = Mathf.Max(lines > 1 ? 50 : 34, r.TextH + r.BelowH + 11);
        }

        static float BelowRoom(Row r) => RowW - 39 - 13 - (r.Mark.Length > 0 ? 18 : 0) - (r.Article != null ? 34 : 0);

        float WordRoom(Row r)
        {
            float room = (r.Half ? HalfW : RowW) - 39 - 13;
            if (r.Mark.Length > 0) room -= 18;
            if (r.Article != null) room -= 32;
            if (r.Beside.Length > 0 && !Under(r)) room -= Mathf.Min(BesideMost, Wide(r.Beside) * 14f / RowSize) + 14;
            return room;
        }

        /// <summary>An article in half a row has no room for its note (whose outfit it is) beside the name: the note goes under it.</summary>
        static bool Under(Row r) => r.Half && r.Article != null && !r.Off && r.Note.Length > 0;

        void Answers(float y)
        {
            for (int i = 0; i < _rows.Count; i++)
            {
                if (_rows[i].Apart && i > 0)
                {
                    UiKit.Image(_body, "rule", RowX + 60, y + ApartH / 2 - 1, RowW - 120, 1, UiStyle.White, new Color32(168, 122, 34, 255));
                    y += ApartH;
                }
                if (_rows[i].Half && i + 1 < _rows.Count && _rows[i + 1].Half)
                {
                    Board(i, RowX, y);
                    Board(i + 1, RowX + RowW - HalfW, y);
                    i++;
                }
                else Board(i, RowX, y);
                y += _rows[i].H + 2;
            }
        }

        void Board(int index, float x, float y)
        {
            var r = _rows[index];
            float w = r.Half ? HalfW : RowW, h = r.H;
            var face = Picture(_body, "answer" + (index + 1), x, y, w, h, "board");
            face.raycastTarget = true;
            var board = face.gameObject.AddComponent<AnswerBoard>();
            var words = UiKit.Stretch(face.transform, "words");
            var plate = Picture(words, "plate", 5, (h - 24) / 2, 24, 24, "plate");
            var number = Write(plate.rectTransform, 0, 0, 24, 24, index < 9 ? (index + 1).ToString() : "", 15, new Color32(243, 207, 116, 255), TextAnchor.MiddleCenter, true, "number", heading: true);
            Outlined(number);
            float at = 39;
            if (r.Mark == "new" || r.Mark == "ready" || r.Mark == "running")
            {
                Outlined(Write(words, at - 2, 0, 16, h, r.Mark == "new" ? "!" : "?", 21, r.Mark == "running" ? (Color)Grey : MarkGold, TextAnchor.MiddleCenter, true, "mark"));
                at += 18;
            }
            if (r.Article != null) { Icon(words, at, (h - 28) / 2, 28, r.Article, true); at += 34; }
            // the words with their odds above, what may come of it below them
            float room = r.Room, upper = Under(r) ? h - 19 : r.BelowH > 0 ? r.TextH + 6 : h;
            var text = Write(words, at, Under(r) ? 2 : 0, room, upper, r.Text, (int)RowSize, Cream, TextAnchor.MiddleLeft, r.Chosen, "text", pitch: Large ? 21 : 19);
            if (r.Half) { text.lineSpacing *= 0.85f; Smaller(text, room * 1.7f, 11); }
            // "(Say nothing.)": something the captain does, not something he says
            if (IsDeed(r.Text) && !Loc.Cjk) text.fontStyle |= FontStyle.Italic;
            Outlined(text);
            string aside = r.Beside, whole = Unbroken(r.Off ? r.Why : r.Note);
            Text note = null, below = null;
            if (Under(r)) Outlined(note = Write(words, at, h - 19, room, 15, aside, 13, Note, TextAnchor.MiddleLeft, false, "note", pitch: 15));
            else if (aside.Length > 0)
            {
                float nw = Mathf.Min(BesideMost, Wide(aside) * 14f / RowSize) + 6;
                note = Write(words, w - 13 - nw, 0, nw, upper, aside, 14, Note, TextAnchor.MiddleRight, false, "note", pitch: 16);
                Outlined(note);
            }
            if (r.BelowH > 0) Outlined(below = Write(words, at, upper - 1, BelowRoom(r), r.BelowH, r.Below, BelowSize, Note, TextAnchor.UpperLeft, false, "below", pitch: BelowPitch));
            // what found no room in the row is said under the pointer
            if (!r.Half && r.Article == null && whole.Length > aside.Length + r.Below.Length + 1) UiTooltip.Attach(face, () => whole);
            r.Board = board;
            board.Set(face, plate, words, text, note, number, r.Half ? "half" : h > 40 ? "tall" : "board", r.Off, r.Chosen, below);
            board.Hover = on => { if (on) { _lit = index; Light(); } };
            board.Go = () => Use(index);
            board.Lit = index == _lit;
            if (r.Article != null) UiTooltip.Attach(face, () => UiText.ItemTooltip(Bag(r.Article)));
        }

        /// <summary>An answer all in brackets is a deed.</summary>
        internal static bool IsDeed(string words) => words.Length > 2 && (words[0] == '(' || words[0] == '（') && (words[words.Length - 1] == ')' || words[words.Length - 1] == '）');

        void Light() { for (int i = 0; i < _rows.Count; i++) if (_rows[i].Board != null) _rows[i].Board.Lit = i == _lit; }

        void Use(int index)
        {
            if (index < 0 || index >= _rows.Count || _rows[index].Off) return;
            _rows[index].Go?.Invoke();
        }

        /// <summary>The page's rows for a test driver: number, words, note ("off:" and the reason when it cannot be chosen).</summary>
        internal string Describe() => string.Join("\n", _rows.Select((r, i) => (i + 1) + " " + r.Mark + " " + r.Text + " | " + (r.Off ? "off: " + r.Why : r.Note).Replace("\n", " / ")));

        // ---- keys -------------------------------------------------------------------------------------------------------------------

        static readonly Key[] Digits = { Key.Digit1, Key.Digit2, Key.Digit3, Key.Digit4, Key.Digit5, Key.Digit6, Key.Digit7, Key.Digit8, Key.Digit9 };
        static readonly Key[] Pad9 = { Key.Numpad1, Key.Numpad2, Key.Numpad3, Key.Numpad4, Key.Numpad5, Key.Numpad6, Key.Numpad7, Key.Numpad8, Key.Numpad9 };

        /// <summary>The window's keys; true when one was used up. A page takes none for its first quarter of a second, so a
        /// double press never answers two pages.</summary>
        internal bool Keys(Keyboard kb)
        {
            for (int i = 0; i < 9; i++)
                if (kb[Digits[i]].wasPressedThisFrame || kb[Pad9[i]].wasPressedThisFrame) return Press("" + (i + 1));
            if (kb.downArrowKey.wasPressedThisFrame) return Press("down");
            if (kb.upArrowKey.wasPressedThisFrame) return Press("up");
            if (kb.pageDownKey.wasPressedThisFrame) return Press("pagedown");
            if (kb.pageUpKey.wasPressedThisFrame) return Press("pageup");
            if (kb.backspaceKey.wasPressedThisFrame) return Press("back");
            if (kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame) return Press("enter");
            return false;
        }

        internal bool Press(string key)
        {
            bool early = Time.unscaledTime - _shownAt < 0.25f;
            switch (key)
            {
                case "down": case "up":
                {
                    int step = key == "down" ? 1 : -1, at = _lit < 0 ? (step > 0 ? -1 : 0) : _lit;
                    for (int i = 0; i < _rows.Count; i++)
                    {
                        at = (at + step + _rows.Count) % _rows.Count;
                        if (!_rows[at].Off) break;
                    }
                    _lit = at;
                    Light();
                    return true;
                }
                case "enter":
                    if (_lit < 0) return false; // the chat's key, as long as nothing is highlighted
                    if (!early) Use(_lit);
                    return true;
                case "back":
                    if (!early) Back();
                    return true;
                case "pageup": case "pagedown":
                    if (_scroll == null) return false;
                    float over = Mathf.Max(1, _scroll.content.sizeDelta.y - _scroll.viewport.rect.height);
                    _scroll.verticalNormalizedPosition = Mathf.Clamp01(_scroll.verticalNormalizedPosition + (key == "pageup" ? 1 : -1) * (_scroll.viewport.rect.height - Pitch) / over);
                    return true;
                default:
                    if (!int.TryParse(key, out int number) || number < 1 || number > _rows.Count) return false;
                    if (!early) { _lit = number - 1; Light(); Use(number - 1); }
                    return true;
            }
        }

        /// <summary>One page back; from the first page goodbye.</summary>
        internal void Back()
        {
            // a page the server says nothing about is one of an NPC's services: back to his first page
            int back = _page != null ? _page.Back : NpcDialogPanel.MenuOption;
            if (back == 0) _panel.Leave();
            else Once(() => _panel.Choose(_message.ObjectId, back));
        }
    }

    /// <summary>A text that is shown as it is: LocSweep does not look its words up again (a German word can be an English one).</summary>
    public sealed class LocDone : MonoBehaviour { }

    /// <summary>Gilt letters: light above, brown below.</summary>
    public sealed class TextGradient : BaseMeshEffect
    {
        static readonly Color32 Top = new Color32(255, 232, 142, 255), Bottom = new Color32(178, 120, 28, 255);
        public override void ModifyMesh(VertexHelper vh)
        {
            if (!IsActive()) return;
            var v = new UIVertex();
            for (int i = 0; i < vh.currentVertCount; i++)
            {
                vh.PopulateUIVertex(ref v, i);
                v.color = i % 4 < 2 ? Top : Bottom;
                vh.SetUIVertex(v, i);
            }
        }
    }

    /// <summary>One answer: a carved board that lights up under the pointer or the arrow keys and gives way when pressed.</summary>
    public sealed class AnswerBoard : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IPointerDownHandler, IPointerUpHandler, IPointerClickHandler
    {
        public Action Go;
        public Action<bool> Hover;
        RawImage _face, _plate;
        RectTransform _words;
        Text _text, _note, _below, _number;
        string _size;
        bool _off, _chosen, _lit, _down;

        public bool Chosen { get => _chosen; set { _chosen = value; Show(); } }
        public bool Off { get => _off; set { _off = value; Show(); } }
        public bool Lit { get => _lit; set { _lit = value; Show(); } }

        internal void Set(RawImage face, RawImage plate, RectTransform words, Text text, Text note, Text number, string size, bool off, bool chosen, Text below = null)
        {
            _face = face; _plate = plate; _words = words; _text = text; _note = note; _below = below; _number = number; _size = size; _off = off; _chosen = chosen;
            Show();
        }

        void Show()
        {
            if (_face == null) return;
            string state = _off ? "-off" : _down ? "-down" : _lit || _chosen ? "-lit" : "";
            _face.texture = TimberKit.Texture(_size + state);
            if (_plate != null) _plate.texture = TimberKit.Texture("plate" + state);
            _text.color = _off ? new Color32(176, 172, 160, 255) : _down ? new Color32(233, 207, 144, 255) : _lit || _chosen ? new Color32(255, 246, 216, 255) : new Color32(246, 230, 187, 255);
            if (_number != null) _number.color = _off ? new Color32(181, 177, 166, 255) : new Color32(243, 207, 116, 255);
            if (_note != null) _note.color = _off ? new Color32(201, 194, 178, 255) : new Color32(228, 212, 166, 255);
            if (_below != null) _below.color = _off ? new Color32(201, 194, 178, 255) : new Color32(228, 212, 166, 255);
            _words.anchoredPosition = _down && !_off ? new Vector2(1, -1) : Vector2.zero;
        }

        public void OnPointerEnter(PointerEventData e) { if (!_off) Hover?.Invoke(true); }
        public void OnPointerExit(PointerEventData e) { _down = false; Show(); if (!_off) Hover?.Invoke(false); }
        public void OnPointerDown(PointerEventData e) { if (e.button == PointerEventData.InputButton.Left) { _down = true; Show(); } }
        public void OnPointerUp(PointerEventData e) { _down = false; Show(); }
        public void OnPointerClick(PointerEventData e) { if (e.button == PointerEventData.InputButton.Left && !_off && !e.dragging) Go?.Invoke(); }
        void OnDisable() { _down = false; }
    }
}

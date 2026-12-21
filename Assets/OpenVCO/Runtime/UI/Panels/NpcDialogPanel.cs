using OpenVCO.Bots.Navigation;
using OpenVCO.Protocol;
using UnityEngine;
using UnityEngine.UI;

namespace OpenVCO.UI
{
    /// <summary>
    /// NPC dialogue (DlgNpcMenu.xml: C3DtMultiListBox "dlgnpcmenu" at 0,185, viewrect 20,70-300,235, lineheight 18, the
    /// NPC's name in lblTitle): the server's text lines and options; clicking an option sends it back (0x09). Every line,
    /// wrapped continuation lines included, takes one 18 px row; text lines in 0xB2AD8A, options in 0xDFB943 (1.21 audit:
    /// bank clerk / docker menus), type-2 options prefixed with numtostring.ini [DlgNpcMenu] 0 ("|"), the option under the
    /// mouse on a slate select bar across the list (showselectbar). Opening a shop/bank/tutor from an option keeps the menu up.
    /// </summary>
    public sealed class NpcDialogPanel : UiPanel, IUiInit
    {
        RectTransform _list;
        ScrollRect _scroll;
        const float ViewX = 20, ViewY = 70, ViewW = 280, ViewH = 165, Pitch = 18;
        static readonly Color32 BodyColor = new Color32(178, 173, 138, 255), OptionColor = new Color32(223, 185, 67, 255);
        static readonly Color32 SelectBar = new Color32(82, 112, 117, 51);
        NpcDialogueMessage _dialogue;
        World.EntityView _speaker, _self;

        void SetSpeaker(World.EntityView speaker)
        {
            if (_speaker == speaker) return;
            if (_speaker != null) _speaker.Listener = null;
            if (_self != null) _self.Listener = null;
            _speaker = speaker;
            _self = null;
            if (_speaker == null) return;
            _speaker.Listener = Client.World.Self;
            // the player talks too, with his own take (EntityView.SelfTalkCodes; Soldier96 ANIM-01)
            var world = Game.WorldController.Instance;
            _self = world != null && Client?.World?.Self != null ? world.ViewOf(Client.World.Self.Id) : null;
            if (_self != null) _self.Listener = _speaker.Entity;
        }

        protected override void OnHide() => SetSpeaker(null);

        protected override void OnShow()
        {
            // the warehouse (DlgDepot) opens where this menu sits (0,185): keep its menu under it instead of over it
            var depot = Ui.Panel<WarehousePanel>();
            if (depot.IsOpen) DockUnder(depot);
        }

        Vector2? _home;

        /// <summary>Moves the menu just under another NPC window that takes its place (the warehouse), so neither covers the
        /// other; <see cref="Undock"/> puts it back.</summary>
        public void DockUnder(UiPanel other)
        {
            if (Window == null || other?.Window == null) return;
            var rt = (RectTransform)Window.transform;
            var below = (RectTransform)other.Window.transform;
            if (_home == null) _home = rt.anchoredPosition;
            var mine = new Vector3[4];
            var theirs = new Vector3[4];
            rt.GetWorldCorners(mine);
            below.GetWorldCorners(theirs);
            // corners: 0 bottom-left, 1 top-left; the menu's top-left goes to the other window's bottom-left
            rt.position += new Vector3(theirs[0].x - mine[1].x, theirs[0].y - mine[1].y, 0);
            UiDragHandle.Clamp(rt);
        }

        public void Undock()
        {
            if (_home is Vector2 home && Window != null) ((RectTransform)Window.transform).anchoredPosition = home;
            _home = null;
        }

        /// <summary>The NPC menu on screen (QA: AgentBridge "dialog").</summary>
        public NpcDialogueMessage Current => IsOpen ? _dialogue : null;

        /// <summary>Chooses the first option whose text contains the words (QA).</summary>
        public string ChooseByText(string text)
        {
            var d = Current;
            if (d == null) return "no dialogue";
            foreach (var e in d.Entries)
                if (e.Type != DialogueEntry.Text && e.Text != null && e.Text.IndexOf(text, System.StringComparison.OrdinalIgnoreCase) >= 0) { Choose(d.ObjectId, e.Number); return "chose " + e.Number + " " + e.Text; }
            return "no option " + text;
        }

        public int NpcId => _dialogue?.ObjectId ?? 0;

        public void Init() => Ui.Dialogue += Open;

        protected override VcoWindow Build()
        {
            // DlgNpcMenu.xml left 0 top 185 (the 1.21 audit frame starts at screen x 0)
            var w = OpenXml("dlgnpcmenu", 0, 185);
            if (w == null) w = UiKit.Panel("dlgnpcmenu", "", 350, 255, 0, 185);
            w.SetVisible("scrollbar", false);
            _list = List(w.transform, out _scroll);
            return w;
        }

        void Open(NpcDialogueMessage m)
        {
            // A delayed reply may arrive after the player has already walked away.
            if (!InRange(m.ObjectId)) return;
            // Never over the loading picture: nothing of the player's talks to an NPC while a scene loads (the automatic
            // drivers wait for SceneGate), so a menu arriving then answers a click from the scene before (stale).
            if (!OpenVCO.Game.SceneGate.Shown(Client)) return;
            _dialogue = m;
            Show();
        }

        public override void Refresh()
        {
            if (_list == null || _dialogue == null) return;
            var c = Client;
            var npc = c?.World.Find(_dialogue.ObjectId);
            // "Nico, Skill Tutor": the personal name and title the server gives the NPC (docs/npc-names.md), else his 0.70 name
            Window.SetText("lblTitle", npc != null ? npc.Label : "");
            var portrait = Window.Find("imgNpc");
            if (portrait != null)
            {
                // the server's Photo (interface/icon/<Photo>.tga, the NPC's model id), else the model
                var pic = npc != null ? VcoUi.Sprites.Icon(npc.Int("Photo", npc.Model)) : null;
                var img = portrait.GetComponent<Image>() ?? portrait.gameObject.AddComponent<Image>();
                img.sprite = pic != null ? pic : UiStyle.Slot;
                img.preserveAspect = pic != null;
                img.raycastTarget = false;
            }
            UiKit.Clear(_list);
            string bar = UiText.IniOf("numtostring.ini")?.GetSection("DlgNpcMenu")?.Get("0")?.Trim() ?? "|";
            foreach (var entry in _dialogue.Entries)
            {
                if (entry.Type == DialogueEntry.Text)
                {
                    Line(entry.Text, null, BodyColor);
                    continue;
                }
                int option = entry.Number;
                int id = _dialogue.ObjectId;
                Line((entry.Type == DialogueEntry.Option ? bar : "") + entry.Text, () => Choose(id, option), OptionColor);
            }
            Canvas.ForceUpdateCanvases();
            if (_scroll != null) _scroll.verticalNormalizedPosition = 1f;
        }

        /// <summary>The list area (viewrect 20,70-300,235): rows stacked without gaps, mouse-wheel scrolling.</summary>
        static RectTransform List(Transform parent, out ScrollRect scroll)
        {
            var rt = UiKit.Node(parent, "options", ViewX, ViewY, ViewW, ViewH);
            UiKit.Paint(rt.gameObject, UiStyle.White, new Color(0, 0, 0, 0.001f), true);
            rt.gameObject.AddComponent<RectMask2D>();
            var content = new GameObject("content", typeof(RectTransform)).GetComponent<RectTransform>();
            content.SetParent(rt, false);
            content.anchorMin = new Vector2(0, 1);
            content.anchorMax = new Vector2(1, 1);
            content.pivot = new Vector2(0, 1);
            content.sizeDelta = Vector2.zero;
            var layout = content.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.childControlHeight = true;
            layout.childControlWidth = true;
            layout.childForceExpandHeight = false;
            layout.childForceExpandWidth = true;
            layout.spacing = 0;
            content.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            scroll = rt.gameObject.AddComponent<ScrollRect>();
            scroll.viewport = rt;
            scroll.content = content;
            scroll.horizontal = false;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = Pitch;
            scroll.inertia = false;
            return content;
        }

        /// <summary>One entry: wrapped at the list width, Pitch px per line, glyph tops 3 px under the row top (audit).</summary>
        void Line(string text, System.Action click, Color32 color)
        {
            var go = new GameObject("row", typeof(RectTransform));
            go.transform.SetParent(_list, false);
            var bg = go.AddComponent<Image>();
            bg.sprite = UiStyle.White;
            bg.color = new Color(0, 0, 0, 0);
            bg.raycastTarget = click != null;
            var textGo = new GameObject("text", typeof(RectTransform));
            textGo.transform.SetParent(go.transform, false);
            var t = UiKit.Text(textGo, text ?? "", 12, color, TextAnchor.UpperLeft, true);
            foreach (var fx in textGo.GetComponents<Shadow>()) Object.Destroy(fx);
            var trt = t.rectTransform;
            trt.anchorMin = Vector2.zero;
            trt.anchorMax = Vector2.one;
            trt.offsetMin = new Vector2(0, 0);
            trt.offsetMax = new Vector2(0, -1);
            // the row's height: one 18 px pitch per wrapped line, the lines themselves spaced at the same pitch
            var settings = t.GetGenerationSettings(new Vector2(ViewW, 0));
            var gen = t.cachedTextGeneratorForLayout;
            gen.Populate(string.IsNullOrEmpty(t.text) ? " " : t.text, settings);
            int lines = Mathf.Max(1, gen.lineCount);
            if (lines > 1)
            {
                float natural = Mathf.Abs(gen.lines[1].topY - gen.lines[0].topY) / Mathf.Max(0.01f, t.pixelsPerUnit);
                if (natural > 0.01f) t.lineSpacing = Pitch / natural;
            }
            go.AddComponent<LayoutElement>().preferredHeight = lines * Pitch;
            if (click == null) return;
            var b = go.AddComponent<Button>();
            b.targetGraphic = bg;
            b.transition = Selectable.Transition.ColorTint;
            var colors = b.colors;
            colors.normalColor = new Color(1, 1, 1, 0);
            colors.highlightedColor = SelectBar;
            colors.pressedColor = SelectBar;
            colors.selectedColor = new Color(1, 1, 1, 0);
            colors.colorMultiplier = 1f;
            colors.fadeDuration = 0f;
            b.colors = colors;
            bg.color = Color.white;
            var nav = b.navigation;
            nav.mode = Navigation.Mode.None;
            b.navigation = nav;
            b.onClick.AddListener(() => click());
        }

        void Choose(int npc, int option)
        {
            var c = Client;
            if (c == null) return;
            Audio.VcoAudio.Click("SE3027"); // 0.70 soundlist.ini: interface option selected
            c.ChooseOption(npc, option);
            if (option == (int)DialogueAction.Bye) Hide();
        }

        internal bool InRange(int id)
        {
            var c = Client;
            var npc = c?.World.Find(id);
            if (npc == null) return false;
            var now = OpenVCO.Client.GameClient.Now;
            var (x, z) = c.World.Self.PositionAt(now);
            var (nx, nz) = npc.PositionAt(now);
            float range = AutoPilot.IsDialogueNpc(npc) ? NpcFinder.TalkDistance : 30f;
            return (nx - x) * (nx - x) + (nz - z) * (nz - z) <= range * range;
        }

        public override void Tick()
        {
            if (_dialogue == null || !InRange(NpcId)) { Hide(); return; }
            // A new page can replace the NPC without closing the window. A view can also
            // arrive late or be rebuilt while this menu is still open.
            var world = Game.WorldController.Instance;
            var view = world != null ? world.ViewOf(NpcId) : null;
            SetSpeaker(view != null && view.Entity.Kind == ObjectKind.Npc ? view : null);
        }
    }
}

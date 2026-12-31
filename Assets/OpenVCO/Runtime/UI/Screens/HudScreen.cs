using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using OpenVCO.Client;
using OpenVCO.Client.World;
using OpenVCO.Formats.Ini;
using OpenVCO.Game;
using OpenVCO.Protocol;
using OpenVCO.World;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace OpenVCO.UI
{
    /// <summary>
    /// In-game HUD at the audited 1024x768 positions of the original (vco-server-emulator docs/original-client-reference.md
    /// section 2): compass minimap (dlgMap) with large coordinates, NPC marks and the heading arrow; chat history with the
    /// six tabs and input line (dlgChat / dlgChatHistory); the ship's-wheel control panel (part001) with its seven window
    /// buttons, the F1..F12 shortcut bar with PageUp/PageDown and the calendar drums; the top-right status block (land:
    /// HP / SP / money; sea: hull / sail / sailors / SP / cargo / money); at sea the sail-level bar and the broadside
    /// ammunition bar. Every piece is cut from the install's interface textures by draw.ini rect.
    /// </summary>
    public sealed class HudScreen : UiScreen
    {
        enum Channel { Normal, Private, Public, Team, City, Guild, GuildNotice, Dept, DeptNotice }
        static readonly string[] ChannelButtons = { "btnNormal", "btnPrivate", "btnPublic", "btnTeam", "btnCity", "btnConsay", "btnConaffiche", "btnDeptsay", "btnDeptaffiche" };
        static readonly string[] ChannelImages = { "imgNormal", "imgPrivate", "imgPublic", "imgTeam", "imgCity", "imgConsay", "imgConaffiche", "imgDeptsay", "imgDeptaffiche" };
        static readonly string[] ChannelNames = { "Normal", "Private", "World", "Team", "City", "Guild", "Guild notice", "Dept", "Dept notice" };

        VcoWindow _w;
        // minimap
        RawImage _map;
        RectTransform _mapMask;
        Image _selfMarker;
        readonly List<Image> _dots = new List<Image>();
        // plants, ore and timber (GatherDots) lie under the people's dots; the object each one shows, for its tooltip
        readonly List<(Image Dot, int[] Id)> _gatherDots = new List<(Image, int[])>();
        Text _coordX, _coordZ;
        int _mapScene = -1, _roomMap;
        float _mapCx, _mapCz, _mapW = 1, _mapH = 1;
        bool _hasMap;
        // chat
        RectTransform _chatRoot, _chatView, _chatContent, _chatColumn;
        Image _chatBack;
        ScrollRect _chatScroll;
        InputField _chatInput;
        Channel _channel;
        string _whisperTo = "";
        int _chatTab;
        bool _chatHover, _chatFrozen;
        // chat history height (list part, reference px; the tabs add 20) and the parts that follow it (resize grip)
        float _chatH = 13 * ChatPitch;
        RectTransform _chatEnd, _chatDown, _chatStop, _chatClear, _chatSetup, _chatGrip;
        readonly Image[] _tabs = new Image[6];
        sealed class ChatEntry { public string Rich; public int Tab; public int Icon; public float Time; public GameObject Row; }
        readonly List<ChatEntry> _chatLines = new List<ChatEntry>();
        // hotbar
        readonly ItemSlot[] _hot = new ItemSlot[12];
        Text _pageText;
        readonly Dictionary<string, Vector2> _cooldowns = new Dictionary<string, Vector2>();
        Text[] _drums = new Text[3];
        // status (top-right)
        RectTransform _landStatus, _seaStatus;
        Image _portrait, _provisions, _face;
        StretchBar _hp, _sp, _sHull, _sSail, _sCrew, _sSp;
        StatusFigure _money, _sCargo, _sMoney;
        int _facePhoto;
        // sea controls
        RectTransform _sailBar, _ammoBar;
        readonly Image[] _sailSegs = new Image[4];
        Sprite _segOn, _segOff;
        Text _windText, _speedText, _ammoL, _ammoR;
        Image _reloadL, _reloadR, _ammoIconL, _ammoIconR;
        float _reloadLStart, _reloadLEnd, _reloadRStart, _reloadREnd;
        int _sailLevel = -1;
        // speed level 0..8 ("There are eight speed levels"): the green dashes under the sail bar (part003 149,81-300,84, eight
        // dashes of growing length at 37,220 in the 0.70 captures). Absent after entering a scene until the first sail order,
        // all eight once sailing (also while stopped in a fight), fewer with the slow-down button; the four sails show the
        // movement (furled at 0.0 in the captures even with the dashes lit).
        int _speedLevel = -1, _speedLevelScene;
        Image _dashes;
        static readonly int[] DashEnds = { 4, 18, 34, 52, 72, 95, 121, 149 };
        // target
        RectTransform _targetBox;
        Text _targetName;
        Image _targetHp;
        // prompt
        Text _prompt, _alert, _annTitle, _annText;
        GainNotices _notices;
        bool _exploring;
        RectTransform _explorationFeed;
        readonly Queue<(Text Label, float Until)> _explorationLines = new Queue<(Text, float)>();
        float _promptUntil, _alertUntil, _annUntil;

        /// <summary>0.70: the "Announcement" notice for a [System] line (title from numtostring.ini [SystemInfoTitle]).</summary>
        public void ShowAnnouncement(string text, float seconds = 6f)
        {
            if (_annText == null) return;
            string title = UiText.IniOf("numtostring.ini")?.GetSection("SystemInfoTitle")?.Get("0")?.Trim();
            _annTitle.text = string.IsNullOrEmpty(title) ? "Announcement" : title;
            string t = Escape(text);
            _annText.text = Core.Loc.Tagged(text, "[System]") ? t : Core.Loc.Tr("[System]") + t;
            _annUntil = Time.unscaledTime + seconds;
        }

        public override void Enter()
        {
            _w = VcoUi.Open("hud");
            if (_w == null) return;
            _w.Draggable = false;
            _w.SetVisible("cbbselect", false);
            _w.SetVisible("wndSelectFace", false);
            _w.SetVisible("btn", false);
            BuildMinimap();
            BuildChat();
            BuildPanel();
            BuildStatus();
            BuildSea();
            BuildFindNpc();
            BuildAutopilot();
            BuildTarget();
            BuildMailAndTeam();
            Build070Buttons();
            _prompt = UiKit.Label(_w.transform, 0, 190, 1024, 24, "", 16, UiStyle.Gold, TextAnchor.MiddleCenter, "prompt");
            _prompt.rectTransform.anchorMin = new Vector2(0, 1);
            _prompt.rectTransform.anchorMax = new Vector2(1, 1);
            _prompt.rectTransform.sizeDelta = new Vector2(0, 24);
            _prompt.raycastTarget = false;
            // the centre prompt is drawn above every window (it was hidden under the NPC dialogue / shop)
            var promptCanvas = _prompt.gameObject.AddComponent<Canvas>();
            promptCanvas.overrideSorting = true;
            promptCanvas.sortingOrder = 500;
            // sea alerts (pirates sighted, rammed, boarded): a larger red line above the prompt, pulsing while it shows
            _alert = UiKit.Label(_w.transform, 0, 160, 1024, 28, "", 20, new Color32(255, 70, 40, 255), TextAnchor.MiddleCenter, "alert");
            _alert.rectTransform.anchorMin = new Vector2(0, 1);
            _alert.rectTransform.anchorMax = new Vector2(1, 1);
            _alert.rectTransform.sizeDelta = new Vector2(0, 28);
            _alert.raycastTarget = false;
            _alert.enabled = false;
            var alertCanvas = _alert.gameObject.AddComponent<Canvas>();
            alertCanvas.overrideSorting = true;
            alertCanvas.sortingOrder = 500;
            // 0.70 [System] notices: "Announcement" (numtostring.ini [SystemInfoTitle] 0) over the green line at the top centre
            // (captures 51 / 60 / 63: title (190,190,30) at y 100, text (20,190,30) left-aligned in a 300 px column)
            _annTitle = UiKit.Label(_w.transform, 0, 100, 1024, 18, "", 13, new Color32(200, 200, 30, 255), TextAnchor.MiddleCenter, "announcementTitle");
            _annTitle.fontStyle = FontStyle.Bold;
            _annTitle.rectTransform.anchorMin = new Vector2(0, 1);
            _annTitle.rectTransform.anchorMax = new Vector2(1, 1);
            _annTitle.rectTransform.sizeDelta = new Vector2(0, 18);
            _annText = UiKit.Label(_w.transform, 362, 122, 300, 40, "", 11, new Color32(20, 200, 30, 255), TextAnchor.UpperLeft, "announcementText", true);
            _annText.rectTransform.anchorMin = _annText.rectTransform.anchorMax = new Vector2(0.5f, 1f);
            _annText.rectTransform.pivot = new Vector2(0.5f, 1f);
            _annText.rectTransform.anchoredPosition = new Vector2(0f, -122f);
            foreach (var t in new[] { _annTitle, _annText })
            {
                t.raycastTarget = false; t.enabled = false;
                var o = t.gameObject.AddComponent<Outline>(); o.effectColor = new Color(0, 0, 0, 0.8f);
                // part of the HUD, so an open window covers it: over the window it ran through the title. The line is in the
                // chat as well
            }
            // the 0.70 notice box (control.ini Other_00000808): [Gain], [Upgrade] ... at the bottom centre
            _notices = new GainNotices(_w.transform);
            _explorationFeed = UiKit.Node(_w.transform, "explorationFeed", 0, 0, 285, 0);
            _explorationFeed.anchorMin = _explorationFeed.anchorMax = new Vector2(0.5f, 0.82f);
            _explorationFeed.pivot = new Vector2(0.5f, 1f);
            var feedCanvas = _explorationFeed.gameObject.AddComponent<Canvas>();
            feedCanvas.overrideSorting = true;
            feedCanvas.sortingOrder = 500;
            Ui.Chat += OnChat;
            Ui.SystemMessage += OnSystem;
            Ui.Script += OnScript;
            Ui.Table += OnTable;
            Ui.Items += OnItems;
            WorldController.Selected += OnSelected;
            WorldController.AutoFireCancelled += OnAutoFireOff;
            Ui.Script += OnSeaToggleScript;
            FillChat();
            _localPage = -1;
            _seenServerPage = -1;
            RefreshHotbar();
            WorldLabels.Ensure();
            VcoCursor.Ensure();
        }

        public override void Exit()
        {
            if (Client070Dialogs.Available) Ui.Panel<SysHistoryPanel>().HideQuiet();
            _explorationLines.Clear();
            _exploring = false;
            Ui.Chat -= OnChat;
            WorldLabels.ClearSpeechBubbles();
            Ui.SystemMessage -= OnSystem;
            Ui.Script -= OnScript;
            Ui.Table -= OnTable;
            Ui.Items -= OnItems;
            WorldController.Selected -= OnSelected;
            WorldController.AutoFireCancelled -= OnAutoFireOff;
            Ui.Script -= OnSeaToggleScript;
            VcoUi.Close("hud");
        }

        /// <summary>Places a HUD piece at original 1024x768 pixels; right = docked to the right screen edge.</summary>
        RectTransform Place(string name, float x, float y, float w, float h, bool right = false, bool bottom = false)
        {
            var rt = UiKit.Node(_w.transform, name, x, y, w, h);
            float ax = right ? 1f : 0f, ay = bottom ? 0f : 1f;
            rt.anchorMin = rt.anchorMax = new Vector2(ax, ay);
            rt.pivot = new Vector2(0, 1);
            rt.anchoredPosition = new Vector2(right ? -(1024 - x) : x, bottom ? 768 - y : -y);
            return rt;
        }

        static Sprite P1(int l, int t, int r, int b) => VcoUi.Sprites.Sub("part001", l, t, r, b);
        static Sprite P3(int l, int t, int r, int b) => VcoUi.Sprites.Sub("part003", l, t, r, b);

        static Image Pic(Transform parent, string name, float x, float y, float w, float h, Sprite s, bool raycast = false)
        {
            var img = UiKit.Image(parent, name, x, y, w, h, s, s != null ? Color.white : new Color(0, 0, 0, 0), raycast);
            img.type = Image.Type.Simple;
            return img;
        }

        /// <summary>
        /// The status block's "stretch bar" (control.ini Other_00000559_Other_0000056x): head part003 3,469-20,484, body
        /// 21,469-218,484 stretched, tail 218,469-233,484, the fill ("plan", 224 x 10: red 238,436, white 238,454, green
        /// 238,418, blue 238,472) cut at the value from offset 3,2, the value in the INTERFACE bitmap font at caption_scale 0.6
        /// raised by caption_offset_y 6 over the bar's upper edge. The bar is right-aligned on the frame and grows to the left
        /// (wn_3dwnd FUN_100a0880: length capped at MaxLength 180, x moved by the growth). Land HP and SP take their length from
        /// the maximum: 0.70 captures give 76 px at 100, 78 at 110, 80 at 120 and 211 at 1100 = min(max / 5 + 25, 180) + 31;
        /// the sea bars keep 76 whatever the maximum (hull 400, sail 300, crew 30 all 76 on 103-final-checks/b05).
        /// </summary>
        sealed class StretchBar
        {
            readonly RectTransform _root, _mask, _plan;
            readonly Image _head, _body, _tail;
            readonly VcoBitmapText _caption;
            readonly Text _fallback;
            readonly float _right, _y;
            float _width = -1;
            public string Text = "";

            public StretchBar(Transform parent, string name, float right, float y, Sprite plan)
            {
                _right = right; _y = y;
                _root = UiKit.Node(parent, name, right - 76, y, 76, 15);
                _head = Pic(_root, "head", 0, 0, 17, 15, P3(3, 469, 20, 484), true);
                _body = Pic(_root, "body", 17, 0, 44, 15, P3(21, 469, 218, 484), true);
                _tail = Pic(_root, "tail", 61, 0, 15, 15, P3(218, 469, 233, 484), true);
                _mask = UiKit.Node(_root, "fill", 3, 2, 70, 10);
                _mask.gameObject.AddComponent<RectMask2D>();
                var fill = Pic(_mask, "plan", 0, 0, 224, 10, plan);
                fill.raycastTarget = false;
                _plan = fill.rectTransform;
                _caption = VcoBitmapText.Create(_root, "caption", 0, -6);
                if (_caption != null) _caption.transform.localScale = new Vector3(0.6f, 0.6f, 1f);
                else
                {
                    _fallback = UiKit.Label(_root, 0, -5, 76, 12, "", 10, new Color32(236, 228, 200, 255), TextAnchor.UpperCenter, "value");
                    Outline(_fallback);
                }
            }

            public RectTransform Root => _root;

            public void Set(int value, int max, string text, bool scaleWithMax)
            {
                float w = scaleWithMax ? Mathf.Min(Math.Max(0, max) / 5 + 25, 180) + 31 : 76;
                if (w != _width)
                {
                    _width = w;
                    _root.anchoredPosition = new Vector2(_right - w, -_y);
                    _root.sizeDelta = new Vector2(w, 15);
                    _body.rectTransform.sizeDelta = new Vector2(w - 32, 15);
                    _tail.rectTransform.anchoredPosition = new Vector2(w - 15, 0);
                    if (_fallback != null) _fallback.rectTransform.sizeDelta = new Vector2(w, 12);
                }
                // the fill keeps to the right end and empties from the left (103-final-checks e21 "1051/1100": the gap is at
                // the left; b05 at sea: hull 315/400, sail 258/300, sailors 7+3/30 all dark on the left); the plan art stays put
                float full = w - 6, filled = Mathf.Round(full * Ratio(value, max));
                _mask.anchoredPosition = new Vector2(3 + full - filled, -2);
                _mask.sizeDelta = new Vector2(filled, 10);
                _plan.anchoredPosition = new Vector2(-(full - filled), 0);
                Text = text;
                if (_caption != null)
                {
                    _caption.Text = text;
                    ((RectTransform)_caption.transform).anchoredPosition = new Vector2(Mathf.Round((w - _caption.Width * 0.6f) / 2f), 6);
                }
                else _fallback.text = text;
            }
        }

        /// <summary>Money / cargo figures of the status block: INTERFACE bitmap digits at the bars' default caption scale
        /// 0.7 (0x3f333333), right-aligned at x 988 (56: "59,900,000" 74 px wide, ink 128..137).</summary>
        sealed class StatusFigure
        {
            readonly VcoBitmapText _bitmap;
            readonly Text _fallback;
            readonly float _right;
            public string Text = "";

            public StatusFigure(Transform parent, string name, float right, float y)
            {
                _right = right;
                _bitmap = VcoBitmapText.Create(parent, name, right, y);
                if (_bitmap != null) _bitmap.transform.localScale = new Vector3(0.7f, 0.7f, 1f);
                else
                {
                    _fallback = UiKit.Label(parent, right - 92, y + 3, 92, 18, "", 14, new Color32(240, 232, 205, 255), TextAnchor.UpperRight, name);
                    Outline(_fallback);
                }
            }

            public void Set(string text)
            {
                if (text == Text) return;
                Text = text;
                if (_bitmap == null) { _fallback.text = text; return; }
                _bitmap.Text = text;
                var rt = (RectTransform)_bitmap.transform;
                rt.anchoredPosition = new Vector2(Mathf.Round(_right - _bitmap.Width * 0.7f), rt.anchoredPosition.y);
            }
        }

        static void Outline(Text t)
        {
            var o = t.gameObject.AddComponent<Outline>();
            o.effectColor = new Color(0, 0, 0, 0.85f);
            o.effectDistance = new Vector2(1, -1);
        }

        void OnSelected(int id) => Ui.TargetId = id;

        /// <summary>
        /// 0.70 HUD buttons that wn_3dwnd.dll creates in code from control.ini templates: btn_navigation (quest guide) and
        /// btnSysHistory are created at (978,584) and then laid out beside each other above the wheel, btnMainSailorBar next
        /// to them (RE of the 0.70 wn_3dwnd.dll; the exact re-layout offsets are computed from other controls and are
        /// approximated here as a row of 45x41 buttons from the right).
        /// </summary>
        void Build070Buttons()
        {
            if (!Client070Dialogs.Available) return;
            void Make(string name, float x, string normal, string over, string tip, Action a)
            {
                var sprite = VcoUi.Sprites.Draw(normal);
                if (sprite == null) return;
                // the sailor bar mug sits on the left end of the shortcut bar (0.70 captures: x 392..432, y 678..712 of
                // 1024x768); the quest guide scroll and the system history "!" stand above the wheel
                var rt = x < 0 ? Place(name, 390, 674, 45, 41, false, true) : Place(name, x, 584, 45, 41, true, true);
                var b = UiKit.IconButton(rt, 0, 0, 45, 41, sprite, () => { Audio.VcoAudio.Click("SE3018"); a(); }, name);
                var hover = VcoUi.Sprites.Draw(over);
                if (hover != null)
                {
                    b.transition = Selectable.Transition.SpriteSwap;
                    b.spriteState = new SpriteState { highlightedSprite = hover, pressedSprite = hover };
                }
                UiTooltip.Attach(b, tip);
                _w.Add(name, rt);
            }
            Make("btnNavigation", 978, "btn_navigation_normal", "btn_navigation_into", UiTooltip.Caption("Quest Guide", "Ctrl+T"), () => Ui.Panel<TaskNavigationPanel>().Toggle());
            var nav = _w.Find("btnNavigation");
            if (nav != null) nav.gameObject.AddComponent<GuideFlash>();
            // "Return to Homeland" (0.70 tooltip "Click to return to Homeland", Suspend.ini; BBO calls it "Teleport Back")
            // (wn_3dwnd: control.ini template Other_00000550, draws Other_00000551 / 552 from part12, at the
            // minimap's right edge + 10, y 0). The extra word distinguishes a late click
            // after revival from the ordinary Return home menu command.
            {
                var tb = VcoUi.Sprites.Draw("Other_00000551");
                var rt = Place("btnTeleportBack", 190, 0, tb != null ? 47 : 108, 45);
                void ReturnToPort()
                {
                    if (UiData.Self?.Int("Dead") != 1) return;
                    Audio.VcoAudio.Click("SE3018");
                    Client?.Command("GoHome Dead");
                }
                var b = tb != null ? UiKit.IconButton(rt, 0, 0, 47, 45, tb, ReturnToPort, "btnTeleportBack")
                    : UiKit.Button(rt, 0, 0, 108, 24, "Return to Homeland", ReturnToPort, "btnTeleportBack");
                UiTooltip.Attach(b, () => Core.Loc.Tr(GameWindows.Arrested ? "To the prison" : "Click to return to Homeland (the last port you visited)."));
                var over = VcoUi.Sprites.Draw("Other_00000552");
                if (over != null)
                {
                    b.transition = Selectable.Transition.SpriteSwap;
                    b.spriteState = new SpriteState { highlightedSprite = over, pressedSprite = over };
                }
                _w.Add("btnTeleportBack", rt);
                _teleportBack = rt.gameObject;
                _teleportBack.SetActive(false);
            }
            // "Leave" (wn_3dwnd: control.ini template Other_00000546 "切出场景", draws Other_00000547 / 548 from part12 and the
            // greyed Other_00000549 from part14, at the Teleport Back spot): the server script CanLeaveGroup shows it (1 scene,
            // 2 collecting field), greys it (-1: leaving is refused now, the click gets the reason in the chat) or hides it (0);
            // the click sends LeaveGroup (offshore: out to the world map at the port's sea exit) [RE: wn_3dwnd strings]
            var lg = VcoUi.Sprites.Draw("Other_00000547");
            if (lg != null)
            {
                var rt = Place("btnLeaveGroup", 190, 0, 47, 45);
                _leaveNormal = lg;
                _leaveOver = VcoUi.Sprites.Draw("Other_00000548");
                _leaveGrey = VcoUi.Sprites.Draw("Other_00000549");
                _leaveGroup = UiKit.IconButton(rt, 0, 0, 47, 45, lg, () => { Audio.VcoAudio.Click("SE3018"); Client?.Command("LeaveGroup"); }, "btnLeaveGroup");
                UiTooltip.Attach(_leaveGroup, LeaveGroupTip);
                _w.Add("btnLeaveGroup", rt);
                SetLeaveGroup(0);
            }
            Make("btnSysHistory", 933, "btnSysHistory_normal", "btnSysHistory_into", "<color=" + UiTooltip.Yellow + ">System message history</color>", () => Ui.Panel<SysHistoryPanel>().PlayerToggle());
            // the system message history stands open above the wheel from the start (BBO / 0.70 layout; see SysHistoryPanel)
            Ui.Panel<SysHistoryPanel>().ShowDefault();
            // the Sailor Bar mug (btnMainSailorBar: boat race / quiz minigames) is left out on purpose (user decision)
            // The original has no HUD buttons for the auction, outfits, fleets or routes: they open from NPC options (Bank
            // Clerk "Item consignment", Colonial Minister "Captain fleets", skill tutors "Development routes"), the character
            // sheet's "1 Key Wardrobe" button (Ctrl+C) and the server's own windows (audit 74.7).
        }

        /// <summary>The original hover text of a status element (Suspend.ini, e.g. Other_00000566 HP: value + how it recovers);
        /// null when the install has no such section or a property it names is unknown (the caller's short text is used).</summary>
        static string Tip(string section) => SuspendTips.Render(section, SuspendTips.SelfProp);

        /// <summary>The sea toggles on the bar (Auto fire / Pick Up) redraw when the server flips them.</summary>
        void OnSeaToggleScript(ScriptCommand cmd, ScriptMessage m) { if (CommandPanel.ReadSeaToggles(cmd)) RefreshHotbar(); }

        void OnAutoFireOff() => AddLine("<color=#ffff00>[Prompt]Close automatically fire</color>");

        // ---- minimap ------------------------------------------------------------------------------------------------
        // dlgMap as UILogic_Main 0.70 draws it (vco-server-emulator docs/ui-formats.md "0.70 minimap"): the part003 compass
        // background (Other_00000423) from the XML, a disc of radius 54 centred at (88, 90) showing the scene map
        // (interface/map/<scene>.bmp) unless the map ini says NotShowMap or maptype 1/2 (offshore, instance seas), the brass
        // ring part9 399,26-511,138 over it, the gold fleur part9 435,183-456,200 riding the ring on the camera's side, the
        // blue wind arrow part003 261,281-277,373 (maptype 1..3), the broadside arcs (maptype 1/2/5 with guns in ship
        // equipment slots 4/5) and the coordinates in the INTERFACE bitmap font at (12, 0) and (118, 0). The view radius
        // ("eyeshot") is 10 m on land, 50 on the high seas and the longest gun range + 60 (100 without guns) at sea; on a
        // drawn map the view stays inside the map and the player marker moves off the centre near its edges.

        const float MapCx = 88f, MapCy = 90f, MapR = 54f;
        static readonly Color WedgeColor = new Color32(83, 87, 171, 136);
        static readonly Color MapTint = new Color32(255, 251, 231, 255);

        // The scene-name ribbon stays where Other_00000423 paints it (rows 122..168, the disc's lower rim over its top edge
        // and the ends curling up beside the disc), as 0.70 and BBO draw it. OpenVCO layout change: the caption
        // (wndSenceNameBack / lblSenceName; 0.70 control.ini SceneNameBack 59,145 with a 100 px label) is centred on the
        // ribbon's band under the ring instead (x 27..151, y 147..161: ring bottom 146, gold edge 163) and a long name is
        // drawn smaller (down to CaptionMinScale), then cut with "..". The fleur riding the ring is hidden while it is within
        // FleurHideDeg of straight down, where it would sit on the caption (it shows again further round the ring).
        const float CaptionX = 27f, CaptionY = 147f, CaptionW = 124f, CaptionH = 14f, CaptionMinScale = 0.75f;
        const float FleurHideDeg = 45f;
        Text _captionText;

        sealed class MapShape { public Sprite Sprite; public float W = 6, H = 6; public Color Color = Color.white; public bool Rotate; }
        sealed class MapMark { public RectTransform Rt; public float X, Z, HalfW, HalfH, FileX, FileZ; public Formats.Ui.ExitRings.Icon Icon; public string Name; public bool Ours; }

        Dictionary<int, MapShape> _shapes;
        readonly List<MapMark> _marks = new List<MapMark>();
        readonly MapGates _gates = new MapGates();
        RectTransform _marksRoot, _fleur, _windArrow;
        Image _wedgeL, _wedgeR;
        Sprite _selfLand, _selfSea;
        VcoBitmapText _coordXB, _coordZB;
        int? _mapTypeIni;
        bool _mapHidden;

        /// <summary>Map ini maptype: 0 land / harbour, 1 offshore, 2 instance seas, 3 high seas (1000001/1000003); a scene
        /// without a map ini counts as land or offshore by the player's object kind.</summary>
        int MapType => _mapTypeIni ?? (UiData.AtSea ? 1 : 0);

        void BuildMinimap()
        {
            _layoutSea = null;
            var map = _w.Find("dlgMap");
            if (map == null) return;
            _mapMask = UiKit.Node(map, "minimap", MapCx - MapR, MapCy - MapR, MapR * 2, MapR * 2);
            _mapMask.SetSiblingIndex(0);
            var maskImg = UiKit.Paint(_mapMask.gameObject, UiStyle.Circle, Color.white);
            var mask = _mapMask.gameObject.AddComponent<Mask>();
            mask.showMaskGraphic = false;
            var mapRt = UiKit.Stretch(_mapMask, "map");
            _map = mapRt.gameObject.AddComponent<RawImage>();
            _map.raycastTarget = false;
            _map.color = MapTint;
            // wind arrow and broadside arcs (sea), drawn over the map like the original
            _windArrow = Centred(_mapMask, "windArrow", P3(261, 281, 277, 373), 16, 92, Color.white).rectTransform;
            _wedgeL = Wedge("arcLeft");
            _wedgeR = Wedge("arcRight");
            _marksRoot = UiKit.Stretch(_mapMask, "marks");
            _shapes = LoadShapes();
            for (int i = 0; i < 40; i++)
            {
                var dot = Centred(_mapMask, "gather", null, GatherDots.Size, GatherDots.Size, Color.white);
                dot.raycastTarget = true;
                var shows = new int[1];
                UiTooltip.Attach(dot, () => GatherTip(Client?.World.Find(shows[0])));
                dot.gameObject.SetActive(false);
                _gatherDots.Add((dot, shows));
            }
            for (int i = 0; i < 40; i++)
            {
                var dot = Centred(_mapMask, "dot", null, 6, 6, Color.white);
                dot.gameObject.SetActive(false);
                _dots.Add(dot);
            }
            // the player: interface_main.ini [publicmap] OT_LANDROLE part9 197,135-211,155 (green arrow), OT_SEAROLE /
            // OT_OCEANROLE part9 185,131-194,155 (green ship); both point up and turn with the heading
            _selfLand = VcoUi.Sprites.Sub("part9", 197, 135, 211, 155);
            _selfSea = VcoUi.Sprites.Sub("part9", 185, 131, 194, 155);
            _selfMarker = Centred(_mapMask, "self", _selfLand ?? HudArt.Arrow, 14, 20, _selfLand != null ? Color.white : new Color(0.25f, 0.95f, 0.25f));
            // the compass rose painted on part003 shows through when no map is drawn
            maskImg.color = Color.white;
            var bg = map.GetComponent<Image>();
            if (bg != null) { bg.raycastTarget = true; }
            // brass ring over the disc and the fleur on it
            var ringSprite = VcoUi.Sprites.Sub("part9", 399, 26, 511, 138);
            if (ringSprite != null)
            {
                var ring = UiKit.Image(map, "ring", MapCx - 56, MapCy - 56, 112, 112, ringSprite);
                ring.raycastTarget = false;
                ring.transform.SetSiblingIndex(1);
            }
            var pivot = UiKit.Node(map, "fleurPivot", MapCx, MapCy, 0, 0);
            pivot.SetSiblingIndex(2);
            var fleurSprite = VcoUi.Sprites.Sub("part9", 435, 183, 456, 200);
            if (fleurSprite != null) _fleur = Centred(pivot, "fleur", fleurSprite, 21, 17, Color.white).rectTransform;
            // player coordinates above the disc in the INTERFACE bitmap font ("%4.1f" at x 12 and 118, y 0)
            _coordXB = VcoBitmapText.Create(map, "coordX", 12, 0);
            _coordZB = VcoBitmapText.Create(map, "coordZ", 118, 0);
            _coordX = UiKit.Label(map, 4, 2, 70, 22, "", 18, Color.white, TextAnchor.UpperCenter, "lblCoordX");
            _coordZ = UiKit.Label(map, 104, 2, 70, 22, "", 18, Color.white, TextAnchor.UpperCenter, "lblCoordZ");
            _coordX.fontStyle = _coordZ.fontStyle = FontStyle.Bold;
            Outline(_coordX); Outline(_coordZ);
            _coordX.gameObject.SetActive(_coordXB == null);
            _coordZ.gameObject.SetActive(_coordZB == null);
            BuildCaption();
            _w.On("btnMapSwitch", () => SceneMapPanel.Toggle(Ui));
            // 0.70 map-frame buttons (hud.xml dlgMap): rankings (dlgCelebrityList), find booth, auto-play and auto-path windows
            _w.On("btnCelebrities", () => Ui.Panel<CelebrityListPanel>().Toggle());
            _w.On("btnFindBooth", () => Ui.Panel<FindBoothPanel>().Toggle());
            // OpenVCO layout change: btnAutoPlay opens the Scripts dropdown (BuildAutopilot) instead of dlgAutoPlay, and the
            // btnAutoPath button (the auto-track window) is not shown: Find NPC and Auto navigate in that dropdown replace it.
            // Its slot holds the OpenVCO Market Prices button (MarketButton in UI/Panels/MarketPricesPanel.cs).
            var autoPath = _w.Find("btnAutoPath");
            if (autoPath != null) autoPath.gameObject.SetActive(false);
            var booth = _w.Find("btnFindBooth");
            var marketParent = autoPath != null ? autoPath.parent : booth != null ? booth.parent : null;
            if (marketParent != null)
            {
                // As big as the largest neighbouring map-frame button (the 0.70 auto-path slot is smaller than its
                // neighbours' pictures), centred on the slot so it stays in place.
                float side = 24f;
                foreach (var n in new[] { "btnFindBooth", "btnCelebrities", "btnAutoPlay", "btnMapSwitch" })
                {
                    var nb = _w.Find(n);
                    if (nb != null && nb.sizeDelta.y >= 16f) side = Mathf.Max(side, Mathf.Min(nb.sizeDelta.x, nb.sizeDelta.y));
                }
                side = Mathf.Min(side, 34f);
                var market = MarketButton.Create(autoPath, marketParent, side, () => Ui.Panel<MarketPricesPanel>().Toggle());
                var mrt = (RectTransform)market.transform;
                if (autoPath == null) mrt.anchoredPosition = new Vector2(138f, -27f);
                else
                {
                    // keep the slot's centre: move the pivot to the middle
                    Vector2 c = autoPath.anchoredPosition + Vector2.Scale(new Vector2(0.5f, 0.5f) - autoPath.pivot, autoPath.sizeDelta);
                    mrt.pivot = new Vector2(0.5f, 0.5f);
                    mrt.anchoredPosition = c;
                }
            }
            foreach (var (n, tip) in new[] { ("btnCelebrities", "Rankings"), ("btnFindBooth", "Find a booth") })
            {
                var b = _w.Find(n);
                if (b != null) UiTooltip.AttachIfNone(b, () => "<color=" + UiTooltip.Yellow + ">" + tip + "</color>");
            }
            var sw = _w.Find("btnMapSwitch");
            if (sw != null) UiTooltip.Attach(sw, "<color=" + UiTooltip.Yellow + ">Show the whole map, shortcut </color><color=" + UiTooltip.Green + ">Ctrl+M</color>");
            UiTooltip.Attach(_mapMask.GetComponent<Image>(), () => UiData.Self?.Name ?? "");
        }

        /// <summary>Puts the ribbon caption on the band under the ring, centred both ways (see CaptionX); pure green as in the
        /// 0.70 captures, ST12 (code asks for 10, VcoFonts maps it to the 12 px cell: "Athens Offshore" 74 x 8 px).</summary>
        void BuildCaption()
        {
            var back = _w.Find("wndSenceNameBack");
            var caption = _w.Find("lblSenceName");
            _captionText = caption != null ? caption.GetComponentInChildren<Text>(true) : null;
            if (back == null || caption == null || _captionText == null) return;
            back.anchoredPosition = new Vector2(CaptionX, -CaptionY);
            back.sizeDelta = new Vector2(CaptionW, CaptionH);
            caption.anchoredPosition = Vector2.zero;
            caption.sizeDelta = new Vector2(CaptionW, CaptionH);
            var rt = _captionText.rectTransform;
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = rt.offsetMax = Vector2.zero;
            rt.pivot = new Vector2(0.5f, 0.5f);
            _captionText.color = new Color32(0, 255, 0, 255);
            _captionText.fontSize = 10;
            _captionText.resizeTextForBestFit = false;
            _captionText.alignment = TextAnchor.MiddleCenter;
            _captionText.horizontalOverflow = HorizontalWrapMode.Overflow;
            _captionText.verticalOverflow = VerticalWrapMode.Overflow;
            // the ".." cut only past what the smallest scale still fits
            FitText.Apply(_captionText, CaptionW / CaptionMinScale);
        }

        /// <summary>A caption wider than the band is drawn smaller (not below CaptionMinScale; FitText cuts the rest).</summary>
        void FitCaption()
        {
            if (_captionText == null) return;
            float w = _captionText.preferredWidth;
            float k = w > CaptionW ? Mathf.Max(CaptionMinScale, CaptionW / w) : 1f;
            _captionText.rectTransform.localScale = new Vector3(k, k, 1f);
        }

        /// <summary>An image centred on its parent's centre (anchoredPosition then moves it from there).</summary>
        static Image Centred(Transform parent, string name, Sprite sprite, float w, float h, Color color)
        {
            var img = UiKit.Image(parent, name, 0, 0, w, h, sprite, color);
            var rt = img.rectTransform;
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = Vector2.zero;
            img.raycastTarget = false;
            return img;
        }

        Image Wedge(string name)
        {
            var img = Centred(_mapMask, name, UiStyle.Circle, 2 * MapR, 2 * MapR, WedgeColor);
            img.type = Image.Type.Filled;
            img.fillMethod = Image.FillMethod.Radial360;
            img.fillOrigin = (int)Image.Origin360.Top;
            img.fillClockwise = true;
            img.gameObject.SetActive(false);
            return img;
        }

        /// <summary>interface_main.ini [publicmap] shapes by object kind: a picture from an interface texture (turned with
        /// the heading when Eddy = 1) or a filled rect in an ARGB colour.</summary>
        static Dictionary<int, MapShape> LoadShapes()
        {
            var shapes = new Dictionary<int, MapShape>();
            var s = UiText.IniOf("interface_main.ini")?.GetSection("publicmap");
            if (s == null) return shapes;
            int count = s.GetInt("shape_count", 0);
            for (int i = 0; i < count; i++)
            {
                int? type = s.GetInt(i + ".type");
                if (type == null) continue;
                var rect = Ints(s.Get(i + ".rect"));
                if (rect == null || rect.Length < 4) continue;
                var shape = new MapShape { W = rect[2] - rect[0], H = rect[3] - rect[1], Rotate = s.GetInt(i + ".Eddy", 0) != 0 };
                string image = s.Get(i + ".image");
                if (!string.IsNullOrEmpty(image))
                {
                    string tex = image.Replace("\\\\", "\\").Replace('\\', '/');
                    int slash = tex.LastIndexOf('/');
                    tex = slash >= 0 ? tex.Substring(slash + 1) : tex;
                    int dot = tex.LastIndexOf('.');
                    if (dot > 0) tex = tex.Substring(0, dot);
                    shape.Sprite = VcoUi.Sprites.Sub(tex, rect[0], rect[1], rect[2], rect[3]);
                    if (shape.Sprite == null) continue;
                }
                else
                {
                    var c = Ints(s.Get(i + ".color"));
                    if (c == null || c.Length < 4) continue;
                    shape.Color = new Color32((byte)c[1], (byte)c[2], (byte)c[3], (byte)c[0]);
                }
                shapes[type.Value] = shape;
            }
            return shapes;
        }

        static int[] Ints(string v)
        {
            if (string.IsNullOrWhiteSpace(v)) return null;
            var p = v.Split(',');
            var r = new int[p.Length];
            for (int i = 0; i < p.Length; i++) if (!int.TryParse(p[i].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out r[i])) return null;
            return r;
        }

        void LoadMap(int scene)
        {
            _mapScene = scene;
            _roomMap = Rooms.RoomLibrary.Version;
            _hasMap = false;
            int mapScene = VcoUi.Sprites.MapSceneOf(scene); // stand-in taverns / churches: the template's minimap
            var ini = UiText.IniOf("map/" + mapScene + ".ini");
            var sprite = VcoUi.Sprites.Map(mapScene);
            _mapTypeIni = ini != null ? ini.Global.GetInt("maptype", 0) : (int?)null;
            _mapHidden = ini != null && ini.Global.HasFlag("NotShowMap");
            if (ini != null)
            {
                var g = ini.Global;
                // "centerx/centerz" are the map's minimum corner (the original clamps the view against them)
                _mapCx = g.GetFloat("centerx", 0);
                _mapCz = g.GetFloat("centerz", 0);
                _mapW = Mathf.Max(1, g.GetFloat("width", 1));
                _mapH = Mathf.Max(1, g.GetFloat("height", 1));
                if (sprite != null)
                {
                    _map.texture = sprite.texture;
                    _hasMap = true;
                }
            }
            LoadMarks(ini, mapScene != scene);
            _sceneNameKey = null;
            ShowSceneName(Client);
        }

        /// <summary>Map ini marks (markN.image / rect / x / y / name): exits, services and ports drawn on the disc while they
        /// lie wholly inside it, named on hover. A borrowed map (a stand-in tavern) names the other town's exit: that mark is
        /// left out, the room's own gate brings its ring.</summary>
        void LoadMarks(IniFile ini, bool borrowed)
        {
            foreach (var m in _marks) if (m.Rt != null) UnityEngine.Object.Destroy(m.Rt.gameObject);
            _marks.Clear();
            _gates.Reset();
            if (ini == null || _marksRoot == null) return;
            var g = ini.Global;
            int count = g.GetInt("mark_count", 0);
            for (int i = 0; i < count; i++)
            {
                float mx = g.GetFloat("mark" + i + ".x", float.NaN), mz = g.GetFloat("mark" + i + ".y", float.NaN);
                var rect = Ints(g.Get("mark" + i + ".rect"));
                string image = g.Get("mark" + i + ".image");
                if (float.IsNaN(mx) || float.IsNaN(mz) || rect == null || rect.Length < 4 || string.IsNullOrEmpty(image)) continue;
                if (borrowed && Formats.Ui.ExitRings.IconOf(image, rect) == Formats.Ui.ExitRings.Icon.Exit) continue;
                string tex = image.Replace("\\\\", "\\").Replace('\\', '/');
                int slash = tex.LastIndexOf('/');
                tex = slash >= 0 ? tex.Substring(slash + 1) : tex;
                int dot = tex.LastIndexOf('.');
                if (dot > 0) tex = tex.Substring(0, dot);
                var sprite = VcoUi.Sprites.Sub(tex, rect[0], rect[1], rect[2], rect[3]);
                if (sprite == null) continue;
                float w = rect[2] - rect[0], h = rect[3] - rect[1];
                var img = Centred(_marksRoot, "mark" + i, sprite, w, h, Color.white);
                string name = UiText.Get(MapGates.NameKey(_mapScene, g.Get("mark" + i + ".name")));
                if (!string.IsNullOrEmpty(name))
                {
                    img.raycastTarget = true;
                    UiTooltip.Attach(img, UiText.Spaced(name.Replace('\u0003', ' ').Trim()));
                }
                img.gameObject.SetActive(false);
                _marks.Add(new MapMark { Rt = img.rectTransform, X = mx, Z = mz, FileX = mx, FileZ = mz, HalfW = w / 2, HalfH = h / 2, Icon = Formats.Ui.ExitRings.IconOf(image, rect), Name = Core.Loc.English(name ?? "") });
            }
        }

        /// <summary>Every gate the server sends has its ring where it stands (ExitRings).</summary>
        void PlaceGateRings()
        {
            foreach (var m in _marks) if (m.Ours && m.Rt != null) UnityEngine.Object.Destroy(m.Rt.gameObject);
            _marks.RemoveAll(m => m.Ours);
            foreach (var m in _marks) (m.X, m.Z) = (m.FileX, m.FileZ);
            var file = new List<(Formats.Ui.ExitRings.Icon, float, float, string)>();
            foreach (var m in _marks) file.Add((m.Icon, m.X, m.Z, m.Name));
            var cut = Formats.Ui.ExitRings.Ring;
            foreach (var (mark, x, z, name) in _gates.Arrange(file))
            {
                if (mark >= 0) { (_marks[mark].X, _marks[mark].Z) = (x, z); continue; }
                var sprite = VcoUi.Sprites.Sub("part9", cut[0], cut[1], cut[2], cut[3]);
                if (sprite == null) return;
                float w = cut[2] - cut[0], h = cut[3] - cut[1];
                var img = Centred(_marksRoot, "gate", sprite, w, h, Color.white);
                if (!string.IsNullOrEmpty(name)) { img.raycastTarget = true; UiTooltip.Attach(img, name); }
                img.gameObject.SetActive(false);
                _marks.Add(new MapMark { Rt = img.rectTransform, X = x, Z = z, HalfW = w / 2, HalfH = h / 2, Ours = true });
            }
        }

        string _sceneNameKey;

        /// <summary>The ribbon caption lblSenceName is bound to the scene state's Name (the map name key from
        /// window/map/(scene).ini, audit 2 31a.8); before it arrives the scene's own map ini names it.</summary>
        void ShowSceneName(GameClient c)
        {
            string key = c != null && c.World.SceneProperties.TryGetValue("Name", out object n) && n != null ? n.ToString().Trim() : "";
            if (key == _sceneNameKey) return;
            _sceneNameKey = key;
            _w.SetText("lblSenceName", key.Length > 0 ? UiText.Spaced(UiText.Get(key).Replace('\u0003', ' ').Trim()) : UiData.SceneName(_mapScene));
            FitCaption();
        }

        static float Num(Dictionary<string, object> d, string key)
        {
            if (d == null || !d.TryGetValue(key, out object v) || v == null) return 0f;
            try { return Convert.ToSingle(v, CultureInfo.InvariantCulture); } catch { return 0f; }
        }

        /// <summary>Range of the guns in ship equipment slot 4 (left) / 5 (right): Flight + AddCannonFlight; 0 without guns.</summary>
        static float GunRange(Entity self, int slot, out float fireAngle)
        {
            var gun = UiData.Item(10, slot);
            // 0.70 UILogic_Main reads AddFireAngle (the stunt bonus) beside FireAngle for these fans
            fireAngle = gun != null ? Num(gun, "FireAngle") + Num(self.Properties, "AddFireAngle") : 0f;
            if (gun == null) return 0f;
            float range = Num(gun, "Flight");
            if (range <= 0f && WorldController.Instance != null) range = WorldController.Instance.FireRange;
            return range + Num(self.Properties, "AddCannonFlight");
        }

        /// <summary>"Linen", and under it what kind of thing it is.</summary>
        internal static string GatherTip(Entity e)
        {
            var kind = e != null ? GatherDots.Of(e.Id, e.Int("SelectState", 0)) : GatherDots.Kind.None;
            if (kind == GatherDots.Kind.None) return "";
            string words = Core.Loc.Tr(GatherDots.Words(kind)), name = e.Label ?? e.Name ?? "";
            return name.Length > 0 ? "<color=" + UiTooltip.Yellow + ">" + name + "</color>\n" + words : words;
        }

        void TickMinimap(GameClient c)
        {
            if (_map == null) return;
            if (c.World.SceneId != _mapScene || _roomMap != Rooms.RoomLibrary.Version) LoadMap(c.World.SceneId);
            ShowSceneName(c);
            var self = c.World.Self;
            var (x, z) = self.PositionAt(GameClient.Now);
            int type = MapType;
            if (type == 0 && _hasMap && _gates.Changed(c)) PlaceGateRings();
            bool seaType = type == 1 || type == 2 || type == 5;
            float rangeL = 0f, rangeR = 0f, arcL = 0f, arcR = 0f;
            if (seaType)
            {
                rangeL = GunRange(self, 4, out arcL);
                rangeR = GunRange(self, 5, out arcR);
            }
            float eyeshot = seaType ? (rangeL <= 0f && rangeR <= 0f ? 100f : (int)(Mathf.Max(rangeL, rangeR) + 60f)) : type == 3 ? 50f : 10f;
            bool drawMap = _hasMap && !_mapHidden && type != 1 && type != 2;
            _map.enabled = drawMap && Core.ClientConfig.Current.SmallMapBack; // without it the compass rose shows, the marks stay
            // view centre: the player, kept eyeshot inside the map's edges on a drawn map (the marker then leaves the centre)
            float vx = x, vz = z;
            if (drawMap)
            {
                if (vx - eyeshot < _mapCx) vx = _mapCx + eyeshot;
                if (_mapCx + _mapW < vx + eyeshot) vx = _mapCx + _mapW - eyeshot;
                if (_mapCz + _mapH < vz + eyeshot) vz = _mapCz + _mapH - eyeshot;
                if (vz - eyeshot < _mapCz) vz = _mapCz + eyeshot;
                var uv = UiData.MapUv(vx, vz, _mapCx, _mapCz, _mapW, _mapH);
                float su = 2f * eyeshot / _mapW, sv = 2f * eyeshot / _mapH;
                _map.uvRect = new Rect(uv.x - su / 2, uv.y - sv / 2, su, sv);
            }
            float scale = MapR / eyeshot;
            // map axes are mirrored (see UiData.MapUv): world +x goes left, +z goes down
            Vector2 OnMap(float wx, float wz) => new Vector2(-(wx - vx) * scale, -(wz - vz) * scale);
            var wc = WorldController.Instance;
            var selfView = wc != null ? wc.ViewOf(self.Id) : null;
            float selfYaw = selfView != null ? selfView.transform.eulerAngles.y : 0f;
            bool shipSelf = self.Kind == ObjectKind.SeaSelf || self.Kind == ObjectKind.OceanSelf;
            var selfSprite = shipSelf ? _selfSea : _selfLand;
            if (selfSprite != null && _selfMarker.sprite != selfSprite)
            {
                _selfMarker.sprite = selfSprite;
                _selfMarker.rectTransform.sizeDelta = new Vector2(selfSprite.rect.width, selfSprite.rect.height);
            }
            _selfMarker.rectTransform.anchoredPosition = OnMap(x, z);
            _selfMarker.rectTransform.localEulerAngles = new Vector3(0, 0, 180f - selfYaw);
            // other objects by kind ([publicmap] shapes), only while wholly inside the disc
            int used = 0, gathers = 0;
            foreach (var e in c.World.Entities.Values)
            {
                if (e.Id == self.Id || e.Category == EntityCategory.Self) continue;
                var gather = GatherDots.Of(e.Id, e.Int("SelectState", 0));
                if (gather != GatherDots.Kind.None)
                {
                    if (gathers >= _gatherDots.Count) continue;
                    var (gx, gz) = e.PositionAt(GameClient.Now);
                    var g = OnMap(gx, gz);
                    if (g.magnitude + GatherDots.Size / 2f > MapR) continue;
                    var (mark, shows) = _gatherDots[gathers++];
                    mark.gameObject.SetActive(true);
                    mark.sprite = HudArt.GatherDot(gather);
                    mark.rectTransform.anchoredPosition = g;
                    shows[0] = e.Id;
                    continue;
                }
                if (used >= _dots.Count) continue;
                if (_shapes == null || !_shapes.TryGetValue((int)e.Kind, out var shape)) continue;
                var (ex, ez) = e.PositionAt(GameClient.Now);
                var p = OnMap(ex, ez);
                if (p.magnitude + 0.5f * Mathf.Sqrt(shape.W * shape.W + shape.H * shape.H) > MapR) continue;
                var dot = _dots[used++];
                dot.gameObject.SetActive(true);
                dot.sprite = shape.Sprite;
                dot.color = shape.Sprite != null ? Color.white : shape.Color;
                var drt = dot.rectTransform;
                drt.anchoredPosition = p;
                drt.sizeDelta = new Vector2(shape.W, shape.H);
                var view = shape.Rotate && wc != null ? wc.ViewOf(e.Id) : null;
                drt.localEulerAngles = new Vector3(0, 0, view != null ? 180f - view.transform.eulerAngles.y : 0f);
            }
            for (int i = used; i < _dots.Count; i++) _dots[i].gameObject.SetActive(false);
            for (int i = gathers; i < _gatherDots.Count; i++) _gatherDots[i].Dot.gameObject.SetActive(false);
            foreach (var m in _marks)
            {
                var p = OnMap(m.X, m.Z);
                float d = p.magnitude;
                bool inside = MapR - m.HalfW > d && MapR - m.HalfH > d;
                if (m.Rt.gameObject.activeSelf != inside) m.Rt.gameObject.SetActive(inside);
                if (inside) m.Rt.anchoredPosition = p;
            }
            // wind arrow (maptype 1..3): WindOrient radians, the arrow points where the wind blows (0 = down the disc)
            bool showWind = type > 0 && type < 4;
            if (_windArrow.gameObject.activeSelf != showWind) _windArrow.gameObject.SetActive(showWind);
            if (showWind)
            {
                float orient = SceneEnvironment.SceneFloat(c.World.SceneProperties, "WindOrient", 0f);
                _windArrow.localEulerAngles = new Vector3(0, 0, (orient + Mathf.PI) * Mathf.Rad2Deg);
            }
            // broadside arcs: FireAngle wide, centred on each beam, radius range / eyeshot (at most 3 px inside the rim)
            Arc(_wedgeL, seaType && rangeL > 0f, rangeL, arcL, eyeshot, 270f - selfYaw);
            Arc(_wedgeR, seaType && rangeR > 0f, rangeR, arcR, eyeshot, 90f - selfYaw);
            // the fleur rides the ring on the camera's side of the player
            var cam = Camera.main;
            if (_fleur != null && cam != null && selfView != null)
            {
                var d = cam.transform.position - selfView.transform.position;
                var dir = new Vector2(-d.x, -d.z);
                if (dir.sqrMagnitude > 1e-6f)
                {
                    dir.Normalize();
                    bool showFleur = dir.y >= -Mathf.Cos(FleurHideDeg * Mathf.Deg2Rad);   // not on the caption
                    if (_fleur.gameObject.activeSelf != showFleur) _fleur.gameObject.SetActive(showFleur);
                    _fleur.anchoredPosition = dir * (MapR + 7f);
                    _fleur.localEulerAngles = new Vector3(0, 0, Mathf.Atan2(-dir.x, dir.y) * Mathf.Rad2Deg);
                }
            }
            string sx = x.ToString("0.0", CultureInfo.InvariantCulture), sz = z.ToString("0.0", CultureInfo.InvariantCulture);
            if (_coordXB != null) _coordXB.Text = sx.PadLeft(4); else _coordX.text = sx;
            if (_coordZB != null) _coordZB.Text = sz.PadLeft(4); else _coordZ.text = sz;
        }

        static void Arc(Image wedge, bool show, float range, float fireAngle, float eyeshot, float beamAngle)
        {
            if (wedge.gameObject.activeSelf != show) wedge.gameObject.SetActive(show);
            if (!show) return;
            float arc = Mathf.Clamp(fireAngle > 0f ? fireAngle : WorldController.FireArc, 1f, 360f);
            float radius = Mathf.Min(range / eyeshot * MapR, MapR - 3f);
            wedge.rectTransform.sizeDelta = new Vector2(2f * radius, 2f * radius);
            wedge.fillAmount = arc / 360f;
            // Radial360 from the top, clockwise: the filled part is centred arc/2 clockwise of the top
            wedge.rectTransform.localEulerAngles = new Vector3(0, 0, beamAngle + arc / 2f);
        }

        // ---- chat ---------------------------------------------------------------------------------------------------
        // dlgChatHistory: 6 tabs at y 690 (Public / Public Chat / Chat among cities / Guild / Private Chat / Team Chat),
        // stop-scroll / clear / setup buttons in the left column, lines at a 23 px pitch with the channel icon and
        // "[Normal]Name:" prefix, no background until hovered (then 13 lines on interface_main.ini chatColor). dlgChat:
        // the input line with the current mode prefix (Normal Ctrl+1); mode buttons Private (Ctrl+2), City (Ctrl+3), Guild (Ctrl+4),
        // Team (Ctrl+5).

        // the tab captions are the 0.70 text table's CtrlT00000030..35 (DlgChatHistory.xml option0..5); TabShort is the
        // fallback for a tab whose whole caption does not fit the row (the full name stays on the tooltip)
        static readonly string[] TabKeys = { "CtrlT00000030", "CtrlT00000031", "CtrlT00000032", "CtrlT00000033", "CtrlT00000034", "CtrlT00000035" };
        static readonly string[] TabFull = { "Public", "Public Chat", "Inter-city chat", "Guild", "Private Chat", "Team Chat" };
        static readonly string[] TabShort = { "Public", "Public", "Inter-city", "Guild", "Private", "Team" };
        /// <summary>The captions in the other languages: the first tab shows every channel, and "Public" and "Public Chat"
        /// come out as the same word once shortened.</summary>
        static readonly string[] TabWords = { "All channels", "Public Chat", "Inter-city chat", "Guild", "Private Chat", "Team Chat" };
        static readonly string[] TabWordsShort = { "All", "Public", "Cities", "Guild", "Private", "Team" };
        readonly float[] _tabX = new float[6];
        const float ChatPitch = 23f, ChatBottom = 688f;

        /// <summary>The colour of a kind of chat line: the player's own choice (SET CHAT), else the game's.</summary>
        static Color32 ChatColor(int index) => Core.ClientConfig.Current.ChatColorOf(index) is >= 0 and int own ? ColorOf(own) : GameChatColor(index);

        internal static Color32 ColorOf(int rgb) => new Color32((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb, 255);

        internal static Color32 GameChatColor(int index)
        {
            var s = UiText.IniOf("interface_main.ini")?.GetSection("chat");
            string v = s?.Get(index.ToString());
            if (!string.IsNullOrEmpty(v))
            {
                var p = v.Split(',');
                if (p.Length >= 4 && byte.TryParse(p[1].Trim(), out byte r) && byte.TryParse(p[2].Trim(), out byte g) && byte.TryParse(p[3].Trim(), out byte b)) return new Color32(r, g, b, 255);
            }
            switch (index)
            {
                case 1: return new Color32(168, 255, 0, 255);
                case 2: return new Color32(127, 250, 251, 255);
                case 3: return new Color32(0, 207, 195, 255);
                case 4: return new Color32(0, 212, 40, 255);
                case 5: return new Color32(109, 185, 255, 255);
                case 9: return new Color32(223, 185, 67, 255);
                default: return new Color32(252, 241, 218, 255);
            }
        }

        static string Hex(Color32 c) => "#" + c.r.ToString("x2") + c.g.ToString("x2") + c.b.ToString("x2");

        void BuildChat()
        {
            var chat = _w.Find("dlgChat");
            if (chat == null) return;
            // history: a hover area over the bottom-left
            var savedSize = OpenVCO.Core.ClientConfig.Current.WindowPlace(ChatSizeKey);
            if (savedSize != null) _chatH = Mathf.Clamp(savedSize.Y, ChatMinHeight, ChatMaxHeight);
            _chatRoot = Place("chatHistory", 0, ChatBottom - _chatH, 310, _chatH + 20, false, true);
            _chatRoot.SetSiblingIndex(0);
            _chatBack = UiKit.Paint(_chatRoot.gameObject, UiStyle.White, new Color(25 / 255f, 25 / 255f, 25 / 255f, 75 / 255f), true);
            var hover = _chatRoot.gameObject.AddComponent<HoverProbe>();
            hover.Changed = on => { _chatHover = on; LayoutChat(); };
            _chatView = UiKit.Node(_chatRoot, "view", 24, 0, 286, _chatH);
            _chatView.gameObject.AddComponent<RectMask2D>();
            _chatContent = UiKit.Node(_chatView, "content", 0, 0, 286, 10);
            _chatContent.anchorMin = new Vector2(0, 0); _chatContent.anchorMax = new Vector2(1, 0); _chatContent.pivot = new Vector2(0, 0);
            _chatContent.anchoredPosition = Vector2.zero;
            var layout = _chatContent.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.childControlHeight = layout.childControlWidth = true;
            layout.childForceExpandHeight = false;
            layout.childAlignment = TextAnchor.LowerLeft;
            _chatContent.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            _chatScroll = _chatView.gameObject.AddComponent<ScrollRect>();
            _chatScroll.content = _chatContent;
            _chatScroll.horizontal = false;
            _chatScroll.movementType = ScrollRect.MovementType.Clamped;
            _chatScroll.scrollSensitivity = ChatPitch;
            // left column: scroll buttons (hover) and stop-scroll / clear / setup
            _chatColumn = UiKit.Node(_chatRoot, "column", 0, 0, 22, _chatH);
            var sprites = VcoUi.Sprites;
            UiKit.IconButton(_chatColumn, 0, 0, 22, 22, sprites.Draw("Other_00000496_Other_00000234"), () => ScrollChat(+3), "up");
            _chatEnd = (RectTransform)UiKit.IconButton(_chatColumn, 0, _chatH - ChatEndUp, 22, 22, sprites.Draw("Other_00000499_Other_00000234"), () => _chatScroll.verticalNormalizedPosition = 0f, "end").transform;
            _chatDown = (RectTransform)UiKit.IconButton(_chatColumn, 0, _chatH - ChatDownUp, 22, 22, sprites.Draw("Other_00000498_Other_00000234"), () => ScrollChat(-3), "down").transform;
            var stop = UiKit.IconButton(_chatRoot, 0, _chatH - ChatStopUp, 21, 21, sprites.Draw("Other_00000504"), () => _chatFrozen = !_chatFrozen, "btnStopScroll");
            var clear = UiKit.IconButton(_chatRoot, 0, _chatH - ChatClearUp, 22, 22, sprites.Draw("Other_00000502"), ClearChat, "btnClear");
            var setup = UiKit.IconButton(_chatRoot, 0, _chatH - ChatSetupUp, 22, 21, sprites.Draw("Other_00000500"), () => Ui.Panel<ControlPanel>().ShowPage(ControlPanel.Page.Chat), "btnSetup");
            _chatStop = (RectTransform)stop.transform;
            _chatClear = (RectTransform)clear.transform;
            _chatSetup = (RectTransform)setup.transform;
            UiTooltip.Attach(stop, () => _chatFrozen ? "Resume screen scroll" : "Stop screen scroll");
            UiTooltip.Attach(clear, "Clear screen");
            UiTooltip.Attach(setup, "Chat setup");
            // the history can be moved: drag its left button column or tab row (not the camera button)
            UiDragHandle.Attach(_chatRoot.gameObject, _chatRoot, "chatHistory");
            BuildChatTabs(sprites.Draw("Other_00000709"));
            SetChatTab(0);
            // the DragBox at the upper-right corner (control.ini Other_00000241_Other_00000366 "DragBox =
            // Other_00000251_Other_00000372", DragBox.MoveRight, MoveType 2; DlgChatHistory.xml puts it at x 289, y 0): a drag
            // moves the top edge, the bottom-left corner stays (UiResizeGrip); shown with the hover background
            _chatGrip = UiKit.Image(_chatRoot, "DragBox", 289, 0, 21, 22, sprites.Draw("Other_00000251_Other_00000372"), null, true).rectTransform;
            UiResizeGrip.Attach(_chatGrip.gameObject, ChatMinHeight, ChatMaxHeight, () => _chatH, ResizeChat, () =>
            {
                OpenVCO.Core.ClientConfig.Current.SetWindowPlace(ChatSizeKey, new Vector2(0f, _chatH));
                OpenVCO.Core.ClientConfig.Current.SetWindowPlace("chatHistory", _chatRoot.anchoredPosition);
                OpenVCO.Core.ClientConfig.Current.Save();
            });
            UiTooltip.Attach(_chatGrip, "Drag to resize");
            // the mode buttons: the 0.70 client packs the shown ones at a 26 px pitch (the 26 x 27 button frames touch; 0.70
            // HUD capture: frames at x 1.4 / 28.1 / 54.3 / 79.6) instead of DlgChat.xml's 24 px. Its row also has Fleet (ship)
            // and Dealer (head) after Guild, but the protocol has no such channels, so those, btnTransaction and the
            // special-chat lips (btnSpecailChat at x 55, which sat on top of City) stay hidden, and so do their mode
            // pictures, which all sit at (0, 28) above imgNormal (the head over the "[Normal]" input came from imgDealer)
            foreach (var unused in new[] { "btnTransaction", "btnMarine", "btnDealer", "btnSpecailChat", "imgTransaction", "imgMarine", "imgDealer" })
                _w.SetVisible(unused, false);
            string[] keep = { "btnPrivate", "btnTeam", "btnCity", "btnConsay" };
            string[] keys = { "Ctrl+2", "Ctrl+5", "Ctrl+3", "Ctrl+4" };
            string[] modeNames = { "Private Chat", "Team Chat", "Chat among cities", "Guild" };
            Channel[] modes = { Channel.Private, Channel.Team, Channel.City, Channel.Guild };
            for (int i = 0; i < ChannelButtons.Length; i++) _w.SetVisible(ChannelButtons[i], Array.IndexOf(keep, ChannelButtons[i]) >= 0);
            for (int i = 0; i < keep.Length; i++)
            {
                var ch = modes[i];
                var rt = _w.Find(keep[i]);
                if (rt == null) continue;
                rt.anchoredPosition = new Vector2(ModeButtonLeft + ModeButtonPitch * i, rt.anchoredPosition.y);
                _w.On(keep[i], () => SetChannel(_channel == ch ? Channel.Normal : ch));
                UiTooltip.Attach(rt, UiTooltip.Caption(modeNames[i], keys[i]));
            }
            // the mode picture left of the input: click returns to Normal
            var reset = UiKit.IconButton(chat, 0, 28, 26, 27, null, () => SetChannel(Channel.Normal), "btnModeReset");
            reset.GetComponent<Image>().color = new Color(0, 0, 0, 0);
            UiTooltip.Attach(reset, UiTooltip.Caption("Current chat mode (click for Normal)", "Ctrl+1"));
            _chatInput = _w.Get<InputField>("inputword");
            if (_chatInput != null)
            {
                _chatInput.characterLimit = 120;
                _chatInput.onEndEdit.AddListener(OnChatSubmit);
            }
            SetChannel(Channel.Normal);
            Core.Loc.Changed -= ChannelInLanguage;
            Core.Loc.Changed += ChannelInLanguage;
            BuildFaces();
            LayoutChat();
        }

        // the chat list's DragBox limits: the buttons (Option 21, Clear 22, Stop 21, DownEnd 22) and the scroll bar's two
        // arrows (22 + 23) at least (FUN_1008e740); at most the list template's full height (RectWork 12,43,310,465)
        const float ChatMinHeight = 21f + 22f + 21f + 22f + 22f + 23f, ChatMaxHeight = 465f;
        const string ChatSizeKey = "chatHistory.size";
        const float ModeButtonLeft = 1f, ModeButtonPitch = 26f;
        // the left column, distance of each button's top above the list bottom: DlgChatHistory.xml btnNormal (stop) 403,
        // btnPrivate (clear) 424, btnPublic (setup) 445 on the 465 px list; the scroll bar's down arrow and btnDownEnd
        // above them as the 0.70 client shows them (12-suburb hover capture: down 584, end 606, stop 629 at 1024x768):
        // down, then end, then stop
        const float ChatDownUp = 107f, ChatEndUp = 85f, ChatStopUp = 62f, ChatClearUp = 41f, ChatSetupUp = 20f;
        // DlgChatHistory.xml: option0..5 at x 0/50/.../250 with the 59 x 18 Other_00000709 frame, so each tab hides the
        // last 9 px of the one before it and the row ends at x 309
        const float TabOverlap = 9f, TabRowEnd = 5 * 50f + 59f, TabPad = 3f;

        /// <summary>The six channel tabs. The 0.70 captions (ST12) are wider than the 50 px each tab shows ("Public Chat" ran
        /// into the next tab), so each tab gets the width of its caption plus padding, the spare width of the original row
        /// (x 0..309) is shared out evenly, and a caption falls back to its short form only when the whole row would not
        /// fit. The frame is the same sprite, 9-sliced so its slanted edge keeps its shape.</summary>
        void BuildChatTabs(Sprite tabSprite)
        {
            if (tabSprite != null && tabSprite.border.sqrMagnitude <= 0f && tabSprite.texture != null)
                tabSprite = Sprite.Create(tabSprite.texture, tabSprite.rect, new Vector2(0f, 1f), tabSprite.pixelsPerUnit, 0,
                    SpriteMeshType.FullRect, new Vector4(10f, 0f, 10f, 0f));
            for (int i = 0; i < 6; i++)
            {
                int tab = i;
                var b = UiKit.IconButton(_chatRoot, i * 50, _chatH + 2, 59, 18, tabSprite, () => SetChatTab(tab), "tab" + i);
                _tabs[i] = b.GetComponent<Image>();
                _tabCaptions[i] = UiKit.Label(b.transform, 0, 2, 50, 14, "", 12, UiStyle.Value, TextAnchor.UpperCenter, "caption");
                _tabCaptions[i].horizontalOverflow = HorizontalWrapMode.Overflow;
                UiTooltip.Attach(b, () => _tabFull[tab]);
            }
            LayoutChatTabs();
            Core.Loc.Changed -= LayoutChatTabs;
            Core.Loc.Changed += LayoutChatTabs;
        }

        readonly Text[] _tabCaptions = new Text[6];
        readonly string[] _tabFull = new string[6];

        void LayoutChatTabs()
        {
            if (_tabCaptions[0] == null) { Core.Loc.Changed -= LayoutChatTabs; return; }
            var captions = _tabCaptions;
            var full = _tabFull;
            for (int i = 0; i < 6; i++)
            {
                string text = UiText.Get(TabKeys[i]);
                full[i] = !Core.Loc.IsEnglish ? Core.Loc.Tr(TabWords[i]) : string.IsNullOrEmpty(text) || text == TabKeys[i] ? TabFull[i] : text.Replace('\u0003', ' ').Trim();
                captions[i].fontSize = 12;
                captions[i].text = full[i];
            }
            float[] w = new float[6];
            float Width(int i, string caption)
            {
                captions[i].text = caption;
                return w[i] = Mathf.Ceil(captions[i].preferredWidth) + 2 * TabPad;
            }
            // the last tab's own 9 px past the others stay free too: the ship's bow of the shortcut bar covers x 300+
            float Need()
            {
                float sum = TabOverlap;
                for (int i = 0; i < 6; i++) sum += Width(i, captions[i].text);
                return sum;
            }
            // the widest captions fall back to their short form until the row fits
            var small = new string[6];
            for (int i = 0; i < 6; i++) small[i] = Core.Loc.IsEnglish ? TabShort[i] : Core.Loc.Tr(TabWordsShort[i]);
            var fitted = OpenVCO.Formats.I18n.CaptionRow.Fit(full, small, caption => Width(0, caption), TabRowEnd - TabOverlap);
            for (int i = 0; i < 6; i++) captions[i].text = fitted[i];
            float spare = Mathf.Max(0f, TabRowEnd - Need()) / 6f;
            float x = 0f;
            for (int i = 0; i < 6; i++)
            {
                float shown = Mathf.Floor(w[i] + spare);
                if (i == 5) shown = TabRowEnd - TabOverlap - x;
                _tabX[i] = x;
                var rt = _tabs[i].rectTransform;
                rt.anchoredPosition = new Vector2(x, -(_chatH + 2));
                rt.sizeDelta = new Vector2(shown + TabOverlap, 18);
                // the caption keeps to the part of the tab the next one does not cover
                var crt = captions[i].rectTransform;
                crt.sizeDelta = new Vector2(shown, crt.sizeDelta.y);
                FitText.Apply(captions[i]);
                x += shown;
            }
        }

        /// <summary>The grip moved the top edge: new list height, the bottom-left corner stays where it is.</summary>
        void ResizeChat(float h)
        {
            if (_chatRoot == null || Mathf.Approximately(h, _chatH)) return;
            float delta = h - _chatH;
            _chatH = h;
            // the pivot is the top-left corner: raise the top by the growth so the bottom does not move
            _chatRoot.anchoredPosition += new Vector2(0f, delta);
            _chatRoot.sizeDelta = new Vector2(310, _chatH + 20);
            _chatColumn.sizeDelta = new Vector2(22, _chatH);
            _chatEnd.anchoredPosition = new Vector2(0, -(_chatH - ChatEndUp));
            _chatDown.anchoredPosition = new Vector2(0, -(_chatH - ChatDownUp));
            _chatStop.anchoredPosition = new Vector2(0, -(_chatH - ChatStopUp));
            _chatClear.anchoredPosition = new Vector2(0, -(_chatH - ChatClearUp));
            _chatSetup.anchoredPosition = new Vector2(0, -(_chatH - ChatSetupUp));
            for (int i = 0; i < _tabs.Length; i++)
                if (_tabs[i] != null) _tabs[i].rectTransform.anchoredPosition = new Vector2(_tabX[i], -(_chatH + 2));
            LayoutChat();
        }

        void ScrollChat(int lines)
        {
            float h = _chatContent.rect.height - _chatView.rect.height;
            if (h <= 0) return;
            _chatScroll.verticalNormalizedPosition = Mathf.Clamp01(_chatScroll.verticalNormalizedPosition + lines * ChatPitch / h);
        }

        void LayoutChat()
        {
            if (_chatRoot == null) return;
            // not hovered: transparent, the last lines only; hovered: 13 lines on the chat background with the scroll column
            _chatBack.color = _chatHover ? new Color(25 / 255f, 25 / 255f, 25 / 255f, Mathf.Clamp(Flow.Config.ChatBackground, 0, 100) / 100f * 0.6f + 75 / 255f * 0.4f) : new Color(0, 0, 0, 0);
            _chatColumn.gameObject.SetActive(_chatHover);
            if (_chatGrip != null) _chatGrip.gameObject.SetActive(_chatHover);
            // hovered: the whole list (13 lines by default, resizable); not hovered: the last 5 lines
            float rowsH = _chatHover ? _chatH : Mathf.Min(5 * ChatPitch, _chatH);
            _chatView.anchoredPosition = new Vector2(24, -(_chatH - rowsH));
            _chatView.sizeDelta = new Vector2(286, rowsH);
            foreach (var e in _chatLines) if (e.Row != null) e.Row.SetActive(_chatHover || Time.unscaledTime - e.Time < 30f);
            if (!_chatHover && _chatScroll != null) _chatScroll.verticalNormalizedPosition = 0f;
        }

        void SetChatTab(int tab)
        {
            _chatTab = tab;
            for (int i = 0; i < 6; i++) if (_tabs[i] != null) _tabs[i].color = i == tab ? Color.white : new Color(0.62f, 0.62f, 0.62f, 1f);
            foreach (var e in _chatLines) { if (e.Row != null) UnityEngine.Object.Destroy(e.Row); e.Row = null; }
            foreach (var e in _chatLines) if (Visible(e)) e.Row = MakeRow(e);
            LayoutChat();
            Canvas.ForceUpdateCanvases();
            if (_chatScroll != null) _chatScroll.verticalNormalizedPosition = 0f;
        }

        bool Visible(ChatEntry e) => _chatTab == 0 || e.Tab == _chatTab || e.Tab < 0;

        void ClearChat()
        {
            foreach (var e in _chatLines) if (e.Row != null) UnityEngine.Object.Destroy(e.Row);
            _chatLines.Clear();
        }

        GameObject MakeRow(ChatEntry e)
        {
            var row = UiKit.Node(_chatContent, "line", 0, 0, 286, ChatPitch);
            var le = row.gameObject.AddComponent<LayoutElement>();
            var icon = HudArt.ChatIcon(e.Icon);
            if (icon != null) Pic(row, "icon", 6, 5, 11, 12, icon);
            var t = UiKit.Label(row, 16, 4, 266, ChatPitch, e.Rich, 12, Color.white, TextAnchor.UpperLeft, "text", true);
            t.lineSpacing = 1.62f;
            if (ChatFaces.Has(e.Rich))
            {
                var faces = new List<ChatFaces.Placed>();
                t.text = ChatFaces.Lay(e.Rich, c => VcoFonts.Advance(t.font, c), 262, faces);
                foreach (var f in faces) Pic(row, "face", 16 + f.X, 1 + f.Line * ChatPitch, 20, 20, FaceSprite(f.Face));
            }
            float h = Mathf.Max(ChatPitch, Mathf.Ceil(t.preferredHeight / ChatPitch) * ChatPitch);
            le.preferredHeight = h;
            le.minHeight = h;
            return row.gameObject;
        }

        /// <summary>A face of 0.70's window/FACE.INI.</summary>
        static Sprite FaceSprite(int face)
        {
            var s = UiText.IniOf("FACE.INI")?.GetSection(face.ToString(CultureInfo.InvariantCulture));
            var r = s?.Get("rect")?.Split(',');
            if (r == null || r.Length != 4) return null;
            int N(int i) => int.TryParse(r[i].Trim(), out int v) ? v : 0;
            return VcoUi.Sprites.Sub(System.IO.Path.GetFileNameWithoutExtension((s.Get("imageid") ?? "").Trim().Replace('\\', '/')), N(0), N(1), N(2), N(3));
        }

        RectTransform _faces, _faceButton;
        Image _barPicture;
        int _caretToEnd = -1;

        /// <summary>dlgChat's wndSelectFace: 6 x 6 cells of 23 pixels. Its definition puts it on the input line itself, below the screen's edge; it
        /// opens above the line, as 0.70 shows it.</summary>
        void BuildFaces()
        {
            _faces = _w.Find("wndSelectFace");
            _faceButton = _w.Find("btnSelectFace");
            var grid = _w.Find("GridSelectFace");
            if (_faces == null || _faceButton == null || grid == null) return;
            for (int i = 0; i < ChatFaces.Count; i++)
            {
                int face = i;
                var sprite = FaceSprite(i);
                if (sprite == null) continue;
                UiTooltip.Attach(UiKit.IconButton(grid, i % 6 * 23, i / 6 * 23, 20, 20, sprite, () => AddFace(face), "face" + i), ChatFaces.Code(i));
            }
            _faces.anchoredPosition = new Vector2(ChatCorner.FacesLeft(_faces.anchoredPosition.x + 26, _faces.rect.width), _faces.rect.height - 12);
            _w.On("btnSelectFace", () => { bool open = !_faces.gameObject.activeSelf; _faces.SetAsLastSibling(); _faces.gameObject.SetActive(open); });
            UiTooltip.Attach(_faceButton, "Faces");
        }

        void AddFace(int face)
        {
            _faces.gameObject.SetActive(false);
            if (_chatInput == null) return;
            string text = _chatInput.text + ChatFaces.Code(face);
            if (text.Length <= _chatInput.characterLimit) _chatInput.text = text;
            FocusChat();
            _caretToEnd = Time.frameCount + 1; // the field selects all when it gets the focus: the next letter would wipe the line
        }

        /// <summary>A click beside the faces closes them; the caret goes behind the face just added.</summary>
        void TickFaces()
        {
            if (_barPicture != null)
            {
                float way = ChatCorner.BarGivesWay(((RectTransform)_w.transform).rect.width);
                if (_barPicture.raycastPadding.x != way) _barPicture.raycastPadding = new Vector4(way, 0f, 0f, 0f);
            }
            if (_caretToEnd >= 0 && Time.frameCount >= _caretToEnd && _chatInput != null && _chatInput.isFocused) { _chatInput.MoveTextEnd(false); _caretToEnd = -1; }
            if (_faces == null || !_faces.gameObject.activeSelf || Mouse.current == null || !Mouse.current.leftButton.wasPressedThisFrame) return;
            Vector2 at = Mouse.current.position.ReadValue();
            if (!RectTransformUtility.RectangleContainsScreenPoint(_faces, at) && !RectTransformUtility.RectangleContainsScreenPoint(_faceButton, at)) _faces.gameObject.SetActive(false);
        }

        /// <summary>The chat's own keys work while a line is being typed as well.</summary>
        public bool ChatTyping => _chatInput != null && _chatInput.isFocused;

        public void FocusChat()
        {
            if (_chatInput == null) return;
            _chatInput.ActivateInputField();
            _chatInput.Select();
        }

        /// <summary>Ctrl+1..5: Normal / Private / City / Guild / Team input mode (0.70 has 2 to 5; Ctrl+1 back to Normal is ours).</summary>
        public void ChatMode(int ctrlDigit)
        {
            switch (ctrlDigit)
            {
                case 1: SetChannel(Channel.Normal); break;
                case 2: SetChannel(Channel.Private); break;
                case 3: SetChannel(Channel.City); break;
                case 4: SetChannel(Channel.Guild); break;
                case 5: SetChannel(Channel.Team); break;
            }
            FocusChat();
        }

        void ChannelInLanguage() { if (_chatInput == null) Core.Loc.Changed -= ChannelInLanguage; else SetChannel(_channel); }

        void SetChannel(Channel ch)
        {
            _channel = ch;
            for (int i = 0; i < ChannelImages.Length; i++) _w.SetVisible(ChannelImages[i], i == (int)ch);
            string label;
            switch (ch)
            {
                case Channel.Private: label = _whisperTo.Length > 0 ? Core.Loc.Tr("To: {0}").Replace("{0}", _whisperTo) : "Private"; break;
                case Channel.City: label = "Cities"; break; // the tab's short word: room for what is typed
                case Channel.Team: label = "Team"; break;
                default: label = ChannelNames[(int)ch]; break;
            }
            // in the language of now, so that its width is known here: the field begins behind it
            _w.SetText("lblCurrChatType", "[" + Core.Loc.Tr(label) + "]");
            var lbl = _w.Find("lblCurrChatType");
            if (lbl == null) return;
            lbl.SetAsLastSibling();
            var caption = lbl.GetComponentInChildren<Text>(true);
            var field = _w.Find("inputword");
            if (caption == null || field == null) return;
            var (wide, x, width) = ChatInputRow.Place(caption.preferredWidth);
            caption.horizontalOverflow = HorizontalWrapMode.Overflow;
            if (caption.preferredWidth > wide)
            {
                string whole = caption.text;
                for (int cut = whole.Length - 2; cut > 1 && caption.preferredWidth > wide; cut--) caption.text = whole.Substring(0, cut) + "..]";
            }
            lbl.sizeDelta = new Vector2(wide, lbl.sizeDelta.y);
            field.anchoredPosition = new Vector2(x, field.anchoredPosition.y);
            field.sizeDelta = new Vector2(width, field.sizeDelta.y);
        }

        void OnChatSubmit(string text)
        {
            var kb = Keyboard.current;
            bool enter = kb != null && (kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame);
            if (!enter) return;
            text = text.Trim();
            _chatInput.text = "";
            if (text.Length > 0) Send(text);
            UnityEngine.EventSystems.EventSystem.current?.SetSelectedGameObject(null);
        }

        /// <summary>QA (AgentBridge "chat"): a line sent as if typed into the chat input and confirmed with Enter.</summary>
        public void QaChat(string text) { if (!string.IsNullOrWhiteSpace(text)) Send(text.Trim()); }

        void Send(string text)
        {
            var c = Client;
            if (c == null) return;
            if (text.StartsWith("@", StringComparison.Ordinal))
            {
                string rest = text.Substring(1);
                int sp = rest.IndexOf(' ');
                if (sp > 0) { _whisperTo = rest.Substring(0, sp); c.Whisper(_whisperTo, rest.Substring(sp + 1)); SetChannel(Channel.Private); }
                return;
            }
            if (ChatShortcut(text, out Channel shortcut, out string said))
            {
                // the 0.70 chat shortcuts (window/SendChat.ini): "/g text" says it on that channel, "/g" alone switches to it
                if (shortcut == Channel.Private)
                {
                    int sp = said.IndexOf(' ');
                    _whisperTo = sp > 0 ? said.Substring(0, sp) : said;
                    SetChannel(Channel.Private);
                    if (sp > 0 && sp < said.Length - 1) c.Whisper(_whisperTo, said.Substring(sp + 1));
                    return;
                }
                SetChannel(shortcut);
                if (said.Length == 0) return;
                text = said;
            }
            else if (text.StartsWith("/", StringComparison.Ordinal)) { c.Say(text); return; }
            switch (_channel)
            {
                case Channel.Normal: c.Say(text); break;
                case Channel.Private:
                    if (_whisperTo.Length == 0)
                    {
                        int sp = text.IndexOf(' ');
                        if (sp <= 0) { AddLine("<color=#ffb070>Type the name, a space, then the message.</color>"); return; }
                        _whisperTo = text.Substring(0, sp);
                        text = text.Substring(sp + 1);
                        SetChannel(Channel.Private);
                    }
                    c.Whisper(_whisperTo, text);
                    break;
                case Channel.Public: c.SayOn(ChatChannel.Public, text); break;
                case Channel.Team: c.SayOn(ChatChannel.Team, text); break;
                case Channel.City: c.SayOn(ChatChannel.City, text); break;
                case Channel.Guild: c.SayOn(ChatChannel.Guild, text); break;
                case Channel.GuildNotice: c.SayOn(ChatChannel.GuildNotice, text); break;
                case Channel.Dept: c.SayOn(ChatChannel.Department, text); break;
                case Channel.DeptNotice: c.SayOn(ChatChannel.DepartmentNotice, text); break;
            }
        }

        /// <summary>
        /// The 0.70 chat shortcuts: window/SendChat.ini sections [0]..[8] are the chat modes in this order (Normal, Private,
        /// Public, Team, City, Guild, Guild notice, Dept, Dept notice; its own comment: "shorcut=p means /p"), each with its
        /// letter: /w normal, /m private ("/m name text"), /g public, /d team, /c city, /h guild, /a guild notice, /z and /x
        /// the department [client]. Soldier96 2026-12-18 CHAT-01: "/g" (the only way to Public Chat, which has no button on the
        /// 0.70 bar) went to the server as a command, and "/w" was taken for whispers.
        /// </summary>
        static Dictionary<string, Channel> _shortcuts;

        static Dictionary<string, Channel> Shortcuts()
        {
            if (_shortcuts != null) return _shortcuts;
            var map = new Dictionary<string, Channel>(StringComparer.OrdinalIgnoreCase);
            var ini = UiText.IniOf("SendChat.ini");
            for (int i = 0; i <= (int)Channel.DeptNotice; i++)
            {
                string key = ini?.GetSection(i.ToString(CultureInfo.InvariantCulture))?.Get("shorcut")?.Trim();
                if (!string.IsNullOrEmpty(key) && !map.ContainsKey(key)) map[key] = (Channel)i;
            }
            if (map.Count == 0)
            {
                string[] letters = { "w", "m", "g", "d", "c", "h", "a", "z", "x" };
                for (int i = 0; i < letters.Length; i++) map[letters[i]] = (Channel)i;
            }
            return _shortcuts = map;
        }

        static bool ChatShortcut(string text, out Channel channel, out string rest)
        {
            channel = Channel.Normal;
            rest = "";
            if (text.Length < 2 || text[0] != '/') return false;
            int sp = text.IndexOf(' ');
            string key = sp < 0 ? text.Substring(1) : text.Substring(1, sp - 1);
            if (!Shortcuts().TryGetValue(key, out channel)) return false;
            rest = sp < 0 ? "" : text.Substring(sp + 1).Trim();
            return true;
        }

        /// <summary>Whisper someone from a window (target frame, friends list).</summary>
        public void StartWhisper(string name)
        {
            _whisperTo = name ?? "";
            SetChannel(Channel.Private);
            FocusChat();
        }


        void FillChat()
        {
            if (_chatContent == null || Client == null) return;
            var lines = Client.World.Chat;
            int from = Math.Max(0, lines.Count - 42);
            // the system lines go back between the chat lines they came after (those older than the shown chat first)
            var sys = Ui.SystemLines;
            var at = new int[sys.Count];
            for (int s = 0; s < sys.Count; s++)
            {
                at[s] = from - 1;
                if (sys[s].After != null)
                    for (int i = lines.Count - 1; i >= from; i--)
                        if (ReferenceEquals(lines[i], sys[s].After)) { at[s] = i; break; }
            }
            for (int s = 0; s < sys.Count; s++) if (at[s] < from) ReplaySystem(sys[s]);
            for (int i = from; i < lines.Count; i++)
            {
                ShowChat(lines[i], live: false);
                for (int s = 0; s < sys.Count; s++) if (at[s] == i) ReplaySystem(sys[s]);
            }
        }

        /// <summary>A system line from before this HUD: one an earlier HUD showed goes back in the chat only; one that came
        /// while no HUD was up (the loading picture) is shown in full now.</summary>
        void ReplaySystem(GameUi.SystemLine s)
        {
            bool missed = !s.Shown;
            s.Shown = true;
            ShowSystem(s.Message, missed);
        }

        static string Escape(string s) => (s ?? "").Replace("<", "\u2039").Replace(">", "\u203a");

        void OnChat(ChatLine line) => ShowChat(line, live: true);

        void ShowChat(ChatLine line, bool live)
        {
            var cfg = Flow.Config;
            int colour = 0, tab = 0, icon = 0;
            string prefix = "[Normal]";
            switch (line.Kind)
            {
                // "c 0 <receiver> <text>" is the echo of the player's own whisper: shown as sent to the receiver
                case ChatKind.Whisper: if (!cfg.ChatPrivate) return; colour = 1; tab = 4; icon = 1; prefix = "[Private]To "; break;
                case ChatKind.Service: colour = 9; tab = -1; icon = 9; prefix = "[GM]"; break;
                case ChatKind.Channel:
                    switch ((ChatChannel)line.Channel)
                    {
                        case ChatChannel.Team: if (!cfg.ChatTeam) return; colour = 3; tab = 5; icon = 3; prefix = "[Team]"; break;
                        // "c 5 <sender> <title> <text>": a whisper received (was shown as ordinary speech)
                        case ChatChannel.Private: if (!cfg.ChatPrivate) return; colour = 1; tab = 4; icon = 1; prefix = "[Private]"; break;
                        case ChatChannel.City: colour = 4; tab = 2; icon = 4; prefix = "[City]"; break;
                        case ChatChannel.Public: if (!cfg.ChatPublic) return; colour = 2; tab = 1; icon = 2; prefix = "[Public]"; break;
                        case ChatChannel.Guild: colour = 5; tab = 3; icon = 5; prefix = "[Guild]"; break;
                        case ChatChannel.GuildNotice: colour = 6; tab = 3; icon = 6; prefix = "[Guild]"; break;
                        case ChatChannel.Department: colour = 7; tab = 3; icon = 7; prefix = "[Dept]"; break;
                        case ChatChannel.DepartmentNotice: colour = 8; tab = 3; icon = 8; prefix = "[Dept]"; break;
                        default: if (!cfg.ChatNormal) return; break;
                    }
                    break;
                default: if (!cfg.ChatNormal) return; break;
            }
            string speaker = string.IsNullOrEmpty(line.Speaker) ? "" : Escape(line.Speaker) + ":";
            AddEntry("<color=" + Hex(ChatColor(colour)) + ">" + Core.Loc.Tr(prefix) + speaker + Escape(line.Text) + "</color>", tab, icon);
            // Rebuilding the chat history must not replay speech over actors in the new scene.
            if (live && line.Kind == ChatKind.Say && ChatFaces.Words(line.Text) is { Length: > 0 } words) ChatBubbles.Say(line.SpeakerId, line.Speaker, words);
        }

        // window/systeminfo.ini: per message kind the chat prefix ([config]), colour ([color] a,r,g,b), sound ([sound]) and
        // whether it also shows in the notice box ([info]: 2, 3, 5, 7, 54; control.ini Other_00000808, UI/GainNotices.cs).
        // Kinds 0..2 keep the audited look (System yellow, Prompt white, Information orange with its popup).
        static IniFile _systemInfo;
        static IniFile SystemInfo => _systemInfo ??= UiText.IniOf("systeminfo.ini");

        static string KindText(string section, int kind) => SystemInfo?.GetSection(section)?.Get(kind.ToString(CultureInfo.InvariantCulture))?.Trim();

        static Color32? KindColour(int kind)
        {
            var p = KindText("color", kind)?.Split(',');
            if (p == null || p.Length < 4) return null;
            byte B(string s) => (byte)Mathf.Clamp(int.TryParse(s.Trim(), out int v) ? v : 255, 0, 255);
            return new Color32(B(p[1]), B(p[2]), B(p[3]), 255);
        }

        static bool KindInBox(int kind) => SystemInfo?.GetSection("info")?.HasFlag(kind.ToString(CultureInfo.InvariantCulture)) ?? false;

        void OnSystem(SystemTextMessage m) => ShowSystem(m, true);

        /// <summary>A system line in the chat; with <paramref name="effects"/> also its sound, notice box, popup or
        /// announcement (false: a line replayed into a new HUD that an earlier one already showed).</summary>
        void ShowSystem(SystemTextMessage m, bool effects)
        {
            int kind = (int)m.Kind;
            if (m.Kind == SystemMessageKind.Battle && !Flow.Config.ChatFight) return;
            // 0.70: [Bulletin] (kind 40) goes to the system message history only, without its sound (SysHistoryPanel)
            if (kind == SysHistoryPanel.BulletinKind && Client070Dialogs.Available) return;
            // Dispatch once, including notices received during loading, never on a history replay.
            if (effects)
            {
                if (kind == GainNotices.SaleKind) Audio.VcoAudio.Ui("SE3006"); // soundlist.ini: transaction coins
                else Audio.VcoAudio.SystemSound(kind);
            }
            if (kind >= 3)
            {
                // [Gain], [Lose], [Battle], [Claninfo] ...: the systeminfo.ini prefix and colour, the notice box for [info] kinds
                string prefix = Core.Loc.Tr(KindText("config", kind) ?? "[System]");
                var kindColour = KindColour(kind) ?? new Color32(255, 255, 0, 255);
                AddEntry("<color=" + Hex(kindColour) + ">" + prefix + Escape(m.Text) + "</color>", -1, 10);
                if (effects && KindInBox(kind) && !Workshop.Quiet)
                {
                    if (_notices != null) _notices.Push(kind, prefix, m.Text, kindColour);
                    else ShowPrompt(m.Text, 3f, kindColour);
                }
                return;
            }
            if (_exploring && m.Kind == SystemMessageKind.Prompt)
            {
                string line = Core.Loc.Tagged(m.Text, "[Prompt]") ? m.Text : Core.Loc.Tr("[Prompt] ") + m.Text;
                AddEntry("<color=#b2dc60>" + Escape(line) + "</color>", -1, 10);
                if (effects) ShowExplorationPrompt(line);
                return;
            }
            string text = Escape(m.Text);
            bool info = Core.Loc.Tagged(m.Text, "[Information]");
            bool prompt = !info && Core.Loc.Tagged(m.Text, "[Prompt]");
            string colour = info ? "#ff7a3c" : prompt ? "#ffffff" : "#ffff00";
            AddEntry("<color=" + colour + ">" + (info || prompt || Core.Loc.Tagged(m.Text, "[System]") ? "" : Core.Loc.Tr("[System]")) + text + "</color>", -1, 10);
            if (!effects) return;
            if (info && Flow.Config.InformationWindow) Ui.Panel<InformationPopup>().Push(m.Text);
            bool v070 = Client070Dialogs.Available;
            // 0.70: every [System] notice (fashion news, pirates, the sinking) shows as the top "Announcement"
            if (v070 && m.Kind == SystemMessageKind.System && !info && !prompt) ShowAnnouncement(m.Text);
            // losing the ship: the System Broadcast parchment in 1.21 (second audit section 18); 0.70 announces it
            if (!v070 && Core.Loc.ToEnglish(m.Text).IndexOf("was sunk by", StringComparison.Ordinal) >= 0) Ui.Panel<SystemBroadcast>().Push(Core.Loc.Tr("[System] ") + m.Text);
            else if (m.Kind == SystemMessageKind.Prompt && !Workshop.Speaks) ShowPrompt(m.Text);
        }

        /// <summary>No gain box is left (a window that opens where they stand).</summary>
        internal void ClearNotices() => _notices?.Clear();

        public void AddLine(string rich) => AddEntry(rich, -1, 10);

        void AddEntry(string rich, int tab, int icon)
        {
            var e = new ChatEntry { Rich = rich, Tab = tab, Icon = icon, Time = Time.unscaledTime };
            _chatLines.Add(e);
            int history = 42;
            while (_chatLines.Count > Mathf.Max(history, 13))
            {
                if (_chatLines[0].Row != null) UnityEngine.Object.Destroy(_chatLines[0].Row);
                _chatLines.RemoveAt(0);
            }
            if (_chatContent == null || !Visible(e)) return;
            e.Row = MakeRow(e);
            if (_chatFrozen) return;
            Canvas.ForceUpdateCanvases();
            if (_chatScroll != null) _chatScroll.verticalNormalizedPosition = 0f;
        }

        /// <summary>Sea alert line (World/Sea/SeaBattleFx): an ambush, a ram, a boarding party.</summary>
        public void ShowAlert(string text, float seconds = 5f)
        {
            // the 0.70 client has no red sea line: the same server notice already shows as the Announcement
            if (_alert == null || Client070Dialogs.Available) return;
            _alert.text = Escape(text);
            _alertUntil = Time.unscaledTime + seconds;
        }

        // The reference at 0:09 shows left-aligned green prompts in a narrow column above the ship.
        // A single incident can report both cause and losses before the next frame.
        void ShowExplorationPrompt(string line)
        {
            if (_explorationLines.Count == 4) UnityEngine.Object.Destroy(_explorationLines.Dequeue().Label.gameObject);
            var label = UiKit.Label(_explorationFeed, 0, 0, _explorationFeed.rect.width, 20, line,
                12, new Color32(178, 220, 96, 255), TextAnchor.UpperLeft, "explorationPrompt", true);
            label.supportRichText = false;
            label.GetComponent<Shadow>().enabled = true;
            label.rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, Mathf.Ceil(label.preferredHeight));
            _explorationLines.Enqueue((label, Time.unscaledTime + 4f));
        }

        void TickExplorationPrompts()
        {
            float now = Time.unscaledTime;
            while (_explorationLines.Count > 0 && _explorationLines.Peek().Until <= now)
                UnityEngine.Object.Destroy(_explorationLines.Dequeue().Label.gameObject);
            float top = 0f;
            foreach (var (label, until) in _explorationLines)
            {
                label.rectTransform.anchoredPosition = new Vector2(0, -top);
                label.canvasRenderer.SetAlpha(Mathf.Clamp01((until - now) / 0.5f));
                top += label.rectTransform.rect.height + 8;
            }
        }

        public void ShowPrompt(string text, float seconds = 4f, Color32? colour = null)
        {
            if (_prompt == null) return;
            _prompt.color = colour ?? (Color32)UiStyle.Gold;
            _prompt.text = Escape(text);
            _promptUntil = Time.unscaledTime + seconds;
        }

        // ---- control panel / shortcut bar -----------------------------------------------------------------------------

        void BuildPanel()
        {
            // the ship's wheel (interface_main.ini [ControlPanel] Option0..6) with the audited functions and shortcuts
            void Bind(string option, string title, string key, string body, Action a)
            {
                _w.On(option, () => { StopFlash(option); a(); });
                var rt = _w.Find(option);
                if (rt != null) UiTooltip.Attach(rt, UiTooltip.Caption(title, key) + (string.IsNullOrEmpty(body) ? "" : "\n" + body));
            }
            Bind("Option0", "Voyage Log", "Ctrl+F", "Tasks, exploration rewards and the archive", () => Ui.Panel<QuestLogPanel>().Toggle());
            Bind("Option1", "Character", "Ctrl+C", "Character Property, equipment and bag", () => GameUi.ToggleCharacter(Ui));
            Bind("Option2", "Ship", "Ctrl+Z", "Your fleet and the ship's cargo", () => Ui.Panel<FleetPanel>().Toggle());
            Bind("Option3", "Interaction", "Ctrl+X", "Team, <color=" + UiTooltip.Yellow + ">Guild</color>, Friends and special interaction", () => Ui.Panel<PartyPanel>().Toggle());
            Bind("Option4", "Instruction", "Ctrl+A", "Character Action Command, Game Function Command and Character Skill Command. <color=" + UiTooltip.Yellow + ">Click</color> an icon to use it; drag it onto the Shortcut Bar.", () => Ui.Panel<CommandPanel>().Toggle());
            Bind("Option5", "Control Panel", "Ctrl+Q", "Display, sound, chat, game functions, operation, exit", () => Ui.Panel<ControlPanel>().Toggle());
            Bind("Option6", "Codex", "Ctrl+G", "Guides, items, monsters, places, quests, ships, skills and pets; search and Go there",
                () => Ui.Panel<CodexPanel>().Toggle());
            // 0.70 wheel (interface_main.ini [ControlPanel] Option7..9; hotkey.ini HOTKEY_EBOOK / HOTKEY_BUY / HOTKEY_SKILL)
            Bind("Option7", "E-book", "Ctrl+E", "The game guide: getting started, controls, cities, skills, ships and monsters", () => Ui.Panel<EbookPanel>().Toggle());
            Bind("Option8", "Item Mall", "Ctrl+B", "", () => Ui.Panel<MessageBoxPanel>().Info("The item mall is not available on this server."));
            // the 0.70 Ctrl+S opens the profession interface (GameUi.ToggleProfession); this button keeps the skill book
            Bind("Option9", "Skills", "", "Your skills, their levels and special skills.\n<color=" + UiTooltip.Yellow + ">Ctrl+S</color>: profession (development route) window", () => Ui.Panel<SkillPanel>().Toggle());
            var panel = _w.Find("ControlPanel");
            if (panel == null) return;
            var bg = panel.GetComponent<Image>();
            if (bg != null) bg.raycastTarget = true;
            _barPicture = bg;
            for (int i = 0; i < 12; i++)
            {
                var slot = UiKit.Slot(panel, 83 + 39 * i, 103, 34, false, "hot" + i);
                slot.Index = i;
                slot.Key.text = "F" + (i + 1);
                // a left click uses the shortcut (as the F key); a drag picks it up: released on another bar cell it moves
                // there, released over the world it is removed (ItemSlot / ItemPickup.DragRelease); a right click removes it
                // (Soldier96 rc6 SKILL-01: "skills cannot be removed from the F-key bar"; the right click used the skill,
                // which repeated the weapon refusal)
                slot.ClickUses = true;
                slot.LeftClick = s => UseHot(s.Index);
                slot.RightClick = s => RemoveHotAbs(s.Tag);
                // a quick second click uses it again: ItemSlot turns a left double click into the right click when no
                // DoubleClick is set, which removed the shortcut (Soldier96 2026-12-26: the Greek Fire Thrower's button vanished
                // from F10, and a third click took the next cell's too)
                slot.DoubleClick = s => UseHot(s.Index);
                slot.Accepts = HotAccepts;
                slot.Dropped = OnHotDrop;
                slot.DroppedOutside = s => RemoveHotAbs(s.Tag);
                _hot[i] = slot;
            }
            // the vocation EXP bar track_mainskillload (0.70 wn_3dwnd: WorkExp / WorkExpMax, tooltip "%s:%d/%d" with
            // numtostring [CommonUse] 25 "Skill Exp"): its trough is part of the panel art, the fill is control.ini main.tga
            // 411,53-894,60 (483 x 7) at offset 3,3 from the bar's corner (87, 90)
            _workFill = Pic(panel, "workExp", 90, 93, 483, 7, VcoUi.Sprites.Sub("main", 411, 53, 894, 60));
            _workFill.type = Image.Type.Filled;
            _workFill.fillMethod = Image.FillMethod.Horizontal;
            _workFill.fillAmount = 0;
            var workHit = UiKit.Image(panel, "workExpHit", 87, 90, 489, 13, UiStyle.White, new Color(0, 0, 0, 0), true);
            UiTooltip.Attach(workHit, () => "<color=" + UiTooltip.Yellow + ">Skill Exp</color>:" + _workExp + "/" + _workExpMax);
            // page up / down (PageUp / PageDown) with the page number
            var up = UiKit.IconButton(panel, 555, 101, 16, 18, P1(221, 158, 237, 176), () => TurnPage(-1), "pageUp");
            var down = UiKit.IconButton(panel, 555, 123, 16, 18, P1(221, 178, 237, 196), () => TurnPage(+1), "pageDown");
            UiTooltip.Attach(up, UiTooltip.Caption("Previous page", "PageUp"));
            UiTooltip.Attach(down, UiTooltip.Caption("Next page", "PageDown"));
            _pageText = UiKit.Label(panel, 571, 113, 14, 16, "0", 13, new Color32(236, 228, 200, 255), TextAnchor.UpperCenter, "page");
            // the three calendar drums (month, day, hour)
            for (int i = 0; i < 3; i++)
            {
                _drums[i] = UiKit.Label(panel, 637 + i * 25, 111, 22, 16, "", 12, new Color32(40, 24, 8, 255), TextAnchor.UpperCenter, "drum" + i);
                _drums[i].fontStyle = FontStyle.Bold;
                _drums[i].GetComponent<Shadow>().effectColor = new Color(1, 0.9f, 0.6f, 0.35f);
            }
            var drumHit = UiKit.Image(panel, "calendar", 634, 108, 78, 22, UiStyle.White, new Color(0, 0, 0, 0), true);
            UiTooltip.Attach(drumHit, () =>
            {
                var c = Client;
                var p = c?.World.SceneProperties;
                int hour = UiText.Int(p, "Hour", 0), month = UiText.Int(p, "Month", 3), day = UiText.Int(p, "Day", 25), year = UiText.Int(p, "Year", 1556);
                return "<color=" + UiTooltip.Yellow + ">Voyage Calendar</color>\n" + month + "/" + day + " " + hour + ":00, Year of " + year;
            });
        }

        void TurnPage(int delta)
        {
            int page = ((Page + delta) % PageCount + PageCount) % PageCount;
            // Soldier96 rc8 SKILL-06: the bar redrew only when the Shortcut table changed, so an empty page never showed (its
            // number and blank slots) and the next PageUp/PageDown counted on from a page the player had not seen. The turn is
            // shown at once and the server's ShortcutPage (saved with the character) follows.
            _localPage = page;
            _turnedAt = Time.unscaledTime;
            Client?.SetShortcutPage(page);
            RefreshHotbar();
        }

        public void PageKey(int delta) => TurnPage(delta);

        /// <summary>Pages of the F1..F12 bar (0.70 shows 0..3 beside the arrows).</summary>
        const int PageCount = 4;
        /// <summary>The page the bar shows (-1: take the server's). The player's turns set it at once; the server's ShortcutPage
        /// replaces it only when it changes by itself (login, the land / sea bar swap), not while the echoes of quick turns
        /// arrive: player bug report 2026-12-17 "I click the up or down arrow ... and it won't move" (an older echo turned the
        /// bar back to a page the player had already left).</summary>
        int _localPage = -1;
        /// <summary>The server's ShortcutPage when last looked at (-1: none yet).</summary>
        int _seenServerPage = -1;
        int _pageScene;
        /// <summary>When the player last turned the page (unscaled time).</summary>
        float _turnedAt = -10f;
        /// <summary>Echoes of the player's own turns arrive within this many seconds.</summary>
        const float TurnEchoSeconds = 2f;
        /// <summary>The page the bar shows now (-1: not drawn yet).</summary>
        int _shownPage = -1;

        int ServerPage => UiData.Self?.Int("ShortcutPage") ?? 0;

        int Page
        {
            get
            {
                int server = ServerPage;
                // a new scene (sailing off, coming ashore): the server's page of the bar it swapped in counts at once
                int scene = Client?.World.SceneId ?? 0;
                if (scene != _pageScene) { _pageScene = scene; _turnedAt = -10f; }
                if (server != _seenServerPage)
                {
                    _seenServerPage = server;
                    if (_localPage < 0 || Time.unscaledTime - _turnedAt > TurnEchoSeconds) _localPage = server;
                }
                if (_localPage < 0 || _localPage >= PageCount) _localPage = Mathf.Clamp(server, 0, PageCount - 1);
                return _localPage;
            }
        }

        /// <summary>The picture the server tells with a shortcut: that of an article none is left of.</summary>
        static int BarPicture(int abs)
        {
            var t = UiData.Table("Shortcut");
            foreach (var r in t.Rows) if (UiData.CellInt(r, t, "Index") == abs) return UiData.CellInt(r, t, "Photo");
            return 0;
        }

        bool TryShortcut(int abs, out int kind, out string name, out int row)
        {
            kind = 0; name = null; row = -1;
            var t = UiData.Table("Shortcut");
            if (t == null) return false;
            var indices = new List<int>();
            foreach (var r in t.Rows) indices.Add(UiData.CellInt(r, t, "Index"));
            indices.Sort();
            foreach (var r in t.Rows)
            {
                if (UiData.CellInt(r, t, "Index") != abs) continue;
                kind = UiData.CellInt(r, t, "Kind");
                name = UiData.Cell(r, t, "Name");
                row = indices.IndexOf(abs);
                return true;
            }
            return false;
        }

        void RefreshHotbar()
        {
            int page = Page;
            for (int i = 0; i < 12; i++)
            {
                var slot = _hot[i];
                if (slot == null) continue;
                int abs = page * 12 + i;
                slot.Tag = abs;
                if (!TryShortcut(abs, out int kind, out string name, out _)) { slot.Clear(); continue; }
                if (kind == UiData.SkillKind)
                {
                    slot.View = kind;
                    // the 0.70 Suspend.ini text with the level's effect (SKILL-03)
                    string refused = OffHand.Refusal(name);
                    slot.Set(UiData.SkillIcon(name), 0, name, SuspendTips.Special(name, SkillPanel.SpecialLevel(name))
                        + (refused == null ? "" : "\n" + UiTooltip.Left + "<color=" + SlotUnlocks.BadColor + ">" + refused + "</color>") + HotHint);
                    // grey while no weapon in either hand is of its kind
                    if (refused != null) slot.IconColor = new Color(0.42f, 0.42f, 0.42f, 1f);
                }
                else if (kind == UiData.EmoteKind)
                {
                    var emote = CommandPanel.Emotes.Find(e => string.Equals(e.Name, name, StringComparison.OrdinalIgnoreCase));
                    slot.View = kind;
                    slot.Set(emote?.Icon, 0, name, (emote?.Caption ?? name) + HotHint);
                }
                else if (kind == PetPanel.Head)
                {
                    slot.View = kind;
                    PetPanel.SetHead(slot, name);
                }
                else if (kind == UiData.CommandKind && name == "PetWindow")
                {
                    slot.View = kind;
                    slot.Set(VcoUi.Sprites.PetPortrait(3320205), 0, name, "Pet management" + HotHint);
                }
                else if (kind == UiData.CommandKind && name == Workshop.Function)
                {
                    slot.View = kind;
                    slot.Set(Workshop.Icon(), 0, name, Workshop.Tooltip() + HotHint);
                }
                else if (kind == UiData.CommandKind && name == OpenVCO.World.MineAim.Function)
                {
                    // Lay mine (BBO-derived sea action): the loaded mine's picture and count
                    slot.View = kind;
                    slot.Set(OpenVCO.World.MineAim.Icon(), OpenVCO.World.MineAim.MineCount, name, OpenVCO.World.MineAim.Tooltip() + HotHint);
                    slot.IconColor = CommandPanel.FunctionTint(name);
                }
                else if (kind == UiData.CommandKind && name == OpenVCO.Game.SwiftStride.Function)
                {
                    // Swift Stride (ours): its boot, lit while it is on
                    slot.View = kind;
                    slot.Set(OpenVCO.Game.SwiftStride.Icon(), 0, name, OpenVCO.Game.SwiftStride.Tooltip(false) + HotHint);
                    if (slot.Icon != null) slot.Icon.color = OpenVCO.Game.SwiftStride.On ? Color.white : new Color(0.78f, 0.78f, 0.78f, 1f);
                }
                else if (kind == UiData.CommandKind && name == OpenVCO.World.FishAction.Function)
                {
                    // Fish (ours): 0.70's Fishing skill picture
                    slot.View = kind;
                    slot.Set(OpenVCO.World.FishAction.Icon(), 0, name, OpenVCO.World.FishAction.Tooltip() + HotHint);
                }
                else if (kind == UiData.CommandKind && name == OpenVCO.World.ShipThrowerAction.Function)
                {
                    // Throw (SHIP-14): the fitted thrower's picture, grey when it cannot be used
                    slot.View = kind;
                    slot.Set(OpenVCO.World.ShipThrowerAction.Icon(), 0, name, OpenVCO.World.ShipThrowerAction.Tooltip() + HotHint);
                    if (slot.Icon != null) slot.Icon.color = OpenVCO.World.ShipThrowerAction.Unusable() == null ? Color.white : new Color(0.5f, 0.5f, 0.5f, 1f);
                }
                else if (kind == UiData.CommandKind)
                {
                    // a Command window function (UI-01): its fun.ini icon and Suspend.ini tooltip
                    slot.View = kind;
                    var icon = CommandPanel.FunctionIcon(name, out string tip);
                    if (icon == null && name == CommandFunctions.Discovery) icon = VcoUi.Sprites.File("TEXTURES/interface/function/explore.tga");
                    slot.Set(icon, 0, name, tip + HotHint);
                    slot.IconColor = CommandPanel.FunctionTint(name);
                }
                else
                {
                    int index = UiData.FindItem(kind, name);
                    var item = index >= 0 ? UiData.Item(kind, index) : null;
                    slot.View = kind;
                    int count = 0, photo = BarPicture(abs);
                    foreach (var pair in UiData.Items(kind)) if (UiText.Str(pair.Value, "Name") == name) count += UiText.Int(pair.Value, "Amount", 1);
                    // none left: its picture as the bar's row tells it, faded, instead of the token for an unknown one
                    slot.Set(UiData.ItemIcon(item ?? new Dictionary<string, object> { ["Name"] = name, ["Photo"] = photo }), count, name, item != null ? UiText.ItemTooltip(item) : UiText.Get(name) + "\n<color=#ff8060>none left</color>");
                    if (item == null && slot.Icon.enabled) slot.Icon.color = new Color(1, 1, 1, 0.35f);
                }
            }
            if (_pageText != null) _pageText.text = page.ToString();
            _shownPage = page;
        }

        void UseHot(int i)
        {
            var c = Client;
            if (c == null || !TryShortcut(Page * 12 + i, out int kind, out string name, out _)) return;
            if (kind == UiData.EmoteKind) { CommandPanel.PlayEmote(name); return; }
            if (kind == PetPanel.Head) { Feeds.Send("PetRoster call " + name.Split(':')[0]); return; }
            if (kind == UiData.CommandKind && name == "PetWindow") { Feeds.Send("PetWindow"); return; }
            if (kind == UiData.CommandKind && name == Workshop.Function) { Ui.Panel<WorkshopPanel>().Use(); return; }
            if (kind == UiData.CommandKind && name == CommandFunctions.Discovery) { CommandPanel.AskExplore(Ui); return; }
            if (kind == UiData.CommandKind && name == OpenVCO.World.MineAim.Function) { OpenVCO.World.MineAim.Toggle(); return; }
            if (kind == UiData.CommandKind && name == OpenVCO.World.ShipThrowerAction.Function) { OpenVCO.World.ShipThrowerAction.Use(); return; }
            if (kind == UiData.CommandKind && name == OpenVCO.World.FishAction.Function) { OpenVCO.World.FishAction.Use(); return; }
            if (kind == UiData.CommandKind && name == OpenVCO.Game.SwiftStride.Function) { OpenVCO.Game.SwiftStride.Toggle(); return; }
            if (kind == UiData.CommandKind) { CommandPanel.UseFunction(Ui, name); return; }
            if (kind == UiData.SkillKind)
            {
                if (SkillPanel.IsPassive(name)) { ShowPrompt(UiText.Skill(name) + " is passive: it works by itself."); return; }
                var t = UiData.Table("UniqueSkill");
                if (t == null) return;
                for (int r = 0; r < t.Rows.Count; r++)
                    if (UiData.Cell(t.Rows[r], t, "Name") == name) { Ui.CastSkill(r); return; }
                ShowPrompt("You have not learned " + UiText.Skill(name) + ".");
                return;
            }
            int index = UiData.FindItem(kind, name);
            if (index >= 0) c.UseItem(kind, index);
            else ShowPrompt(UiText.Get(name) + ": none left.");
        }

        bool IsHot(ItemSlot s) => Array.IndexOf(_hot, s.Origin != null ? s.Origin : s) >= 0;

        /// <summary>What the bar takes: its own shortcuts (moved), special skills, emotes, items of the three bag tabs.</summary>
        bool HotAccepts(ItemSlot target, ItemSlot source) =>
            source.Payload != null && (IsHot(source) || (source.View == UiData.SkillKind && source.Payload is string skill && !SkillPanel.IsPassive(skill))
                || (source.View == UiData.EmoteKind && source.Payload is string)
                || (source.View == PetPanel.Head && source.Payload is string)
                || (source.View == UiData.CommandKind && source.Payload is string name && name.Length > 0)
                || (source.Payload is IDictionary<string, object> && source.View >= 1 && source.View <= 3));

        void OnHotDrop(ItemSlot target, ItemSlot source)
        {
            var c = Client;
            if (c == null || source.Payload == null) return;
            int abs = Page * 12 + target.Index;
            if (IsHot(source))
            {
                // source.Tag = the absolute shortcut slot it was picked from (the page may have turned since)
                if (source.Tag == abs) return;
                if (!TryShortcut(source.Tag, out _, out _, out _)) return;
                // onto a used cell the two change places: none may get lost (Cod 2026-12-24 UI-07; 0.70 overwrote the other)
                c.Command(FormattableString.Invariant($"MoveShortcut {source.Tag} {abs}"));
                return;
            }
            if (source.View == PetPanel.Head && source.Payload is string pet) { c.AddShortcut(abs, PetPanel.Head, pet); return; }
            if (source.View == UiData.SkillKind && source.Payload is string skill)
            {
                if (SkillPanel.IsPassive(skill)) { ShowPrompt(UiText.Skill(skill) + " is passive: it cannot go on the shortcut bar."); return; }
                c.AddShortcut(abs, UiData.SkillKind, skill);
                return;
            }
            if (source.View == UiData.EmoteKind && source.Payload is string emote) { c.AddShortcut(abs, UiData.EmoteKind, emote); return; }
            // Command window functions, Discovery and Pet management included (UI-01)
            if (source.View == UiData.CommandKind && source.Payload is string function) { c.AddShortcut(abs, UiData.CommandKind, function); return; }
            if (source.Payload is IDictionary<string, object> item && source.View >= 1 && source.View <= 3)
                c.AddShortcut(abs, source.View, UiText.Str(item, "Name"));
        }

        /// <summary>The hover line under a shortcut: use, move, remove.</summary>
        static string HotHint => "\n<color=#8a8070>" + OpenVCO.Core.Loc.Tr("Click / F key: use. Drag: move, or off the bar to remove. Right-click: remove.") + "</color>";

        void RemoveHotAbs(int abs)
        {
            if (TryShortcut(abs, out _, out _, out int row)) Client?.RemoveShortcut(row);
        }

        public void HotbarKeys(Keyboard kb)
        {
            Key[] keys = { Key.F1, Key.F2, Key.F3, Key.F4, Key.F5, Key.F6, Key.F7, Key.F8, Key.F9, Key.F10, Key.F11, Key.F12 };
            for (int i = 0; i < keys.Length; i++) if (kb[keys[i]].wasPressedThisFrame) UseHot(i);
        }

        void OnTable(ClientTable t)
        {
            if (t.Name == "Shortcut") RefreshHotbar();
            else if (t.Name == "UniqueSkill") _hotTips = -1; // a level more: its hover text (the table comes before its effects)
        }

        /// <summary>SuspendTips.Version of the shown hover texts; -1: a special skill's level changed.</summary>
        int _hotTips;

        void OnItems(ItemView v)
        {
            // 10: the ship window, whose mine cell feeds the Lay mine action's count
            // the weapons in the hands decide which special skills are grey
            if (v.Id >= 1 && v.Id <= 3 || v.Id == 9 || v.Id == 10 || v.Id == ViewId.Equipped) RefreshHotbar();
        }

        float _nextHotTint;

        void TickCooldowns()
        {
            float now = Time.unscaledTime;
            int page = Page;
            // a page change from the server (login, another client of the account) redraws the bar too
            if (page != _shownPage || _hotTips != SuspendTips.Version) { _hotTips = SuspendTips.Version; RefreshHotbar(); page = Page; }
            // a function that can not be used now is red here as in the Command window [RE wn_3dwnd ToolsBar: the button takes
            // the function's enabled state]; target, team and scene change it at any time
            if (now >= _nextHotTint)
            {
                _nextHotTint = now + 0.25f;
                foreach (var slot in _hot)
                    if (slot != null && slot.View == UiData.CommandKind && slot.Payload is string function) slot.IconColor = CommandPanel.FunctionTint(function);
            }
            for (int i = 0; i < 12; i++)
            {
                var slot = _hot[i];
                if (slot == null || slot.Payload == null) { if (slot != null) slot.SetCooldown(0); continue; }
                float f = 0;
                string name = slot.Payload as string;
                if (name != null && _cooldowns.TryGetValue("s:" + name, out var cd)) f = Mathf.Max(f, Remaining(cd, now));
                // the thrower is thrown by the Grappling stunt (the server's UseShipThrower): its wait is US_HOOK's
                if (name == OpenVCO.World.ShipThrowerAction.Function && _cooldowns.TryGetValue("s:US_HOOK", out var hook)) f = Mathf.Max(f, Remaining(hook, now));
                if (name != null && slot.View != UiData.SkillKind)
                {
                    int index = UiData.FindItem(slot.View, name);
                    var item = index >= 0 ? UiData.Item(slot.View, index) : null;
                    if (item != null && item.ContainsKey("CoolingKind") && _cooldowns.TryGetValue("t:" + UiText.Int(item, "CoolingKind"), out var tc)) f = Mathf.Max(f, Remaining(tc, now));
                    if (_cooldowns.TryGetValue("t:any", out var any)) f = Mathf.Max(f, Remaining(any, now));
                }
                slot.SetCooldown(f);
            }
        }

        static float Remaining(Vector2 cd, float now) => cd.y <= cd.x ? 0 : Mathf.Clamp01((cd.y - now) / (cd.y - cd.x));

        // ---- scripts ------------------------------------------------------------------------------------------------

        void OnScript(ScriptCommand cmd, ScriptMessage m)
        {
            float now = Time.unscaledTime;
            switch (cmd.Verb)
            {
                case "DiscoveryExpedition":
                    _exploring = true;
                    break;
                case "DiscoveryExpeditionEnd":
                    _exploring = false;
                    break;
                case "CanLeaveGroup":
                    SetLeaveGroup(cmd.Int(0));
                    break;
                case "UniqueSkillReload":
                    _cooldowns["s:" + cmd.Word(0)] = new Vector2(now, now + cmd.Int(1) / 1000f);
                    break;
                case "ToolCooling":
                    _cooldowns["t:" + cmd.Word(0)] = new Vector2(now, now + cmd.Int(1) / 1000f);
                    break;
                case "CannonReload":
                    float end = now + cmd.Int(1) / 1000f;
                    if (cmd.Word(0) == "L") { _reloadLStart = now; _reloadLEnd = end; }
                    else { _reloadRStart = now; _reloadREnd = end; }
                    break;
                case "UpdateTaskState":
                    ShowPrompt("Quest progress updated (" + cmd.Int(1) + ")");
                    break;
                case "LogoutTimer":
                    ShowPrompt("Logging out in " + cmd.Int(0) + " s...", cmd.Int(0) + 1);
                    break;
                case "LogoutCancel":
                    ShowPrompt("Logout cancelled.");
                    break;
                case "LogoutOK":
                    Flow.ReturnToCharacterSelect();
                    break;
                case "TopText":
                    ShowPrompt(cmd.Word(1) + " " + cmd.Word(2));
                    break;
                // wn_3dwnd verbs: a soundlist.ini sound (SE3011 task completed, SE3010 found object), and the flashing wheel
                // buttons (interface_main.ini [MainMenu] flashcolor1 / flashcolor2, flashtime) until the window is opened
                case "PlaySound":
                    Audio.VcoAudio.Ui(cmd.Word(0));
                    break;
                case "Found":
                    Audio.VcoAudio.Ui("SE3010");
                    break;
                case "NewTaskFlash":
                    Flash("Option0");
                    break;
                case "FlashRoleButton":
                    Flash("Option1");
                    break;
                case "FlashWorkButton":
                    Flash("Option9");
                    break;
            }
        }

        readonly Dictionary<string, float> _flashUntil = new Dictionary<string, float>();
        readonly Dictionary<string, Color> _flashBase = new Dictionary<string, Color>();
        Color _flashA = new Color32(223, 185, 67, 255), _flashB = new Color32(255, 0, 0, 255);
        float _flashPeriod = -1f;

        /// <summary>Flashes a wheel button (Option0 Logbook, Option1 Character, Option9 Skills) for up to 30 s or until used.</summary>
        void Flash(string option)
        {
            var img = _w?.Find(option)?.GetComponent<Image>();
            if (img == null) return;
            if (_flashPeriod < 0f)
            {
                var s = UiText.IniOf("interface_main.ini")?.GetSection("MainMenu");
                _flashA = ParseArgb(s?.Get("flashcolor1"), _flashA);
                _flashB = ParseArgb(s?.Get("flashcolor2"), _flashB);
                _flashPeriod = Mathf.Max(0.1f, (s?.GetInt("flashtime", 1000) ?? 1000) / 1000f);
            }
            if (!_flashBase.ContainsKey(option)) _flashBase[option] = img.color;
            _flashUntil[option] = Time.unscaledTime + 30f;
        }

        static Color ParseArgb(string v, Color fallback)
        {
            var p = v?.Split(',');
            if (p == null || p.Length < 4) return fallback;
            float C(string s) => Mathf.Clamp01((int.TryParse(s.Trim(), out int i) ? i : 255) / 255f);
            return new Color(C(p[1]), C(p[2]), C(p[3]), 1f);
        }

        void StopFlash(string option)
        {
            if (!_flashUntil.Remove(option)) return;
            var img = _w?.Find(option)?.GetComponent<Image>();
            if (img != null && _flashBase.TryGetValue(option, out var c)) img.color = c;
        }

        void TickFlash()
        {
            if (_flashUntil.Count == 0) return;
            float now = Time.unscaledTime;
            foreach (var key in new List<string>(_flashUntil.Keys))
            {
                if (now > _flashUntil[key]) { StopFlash(key); continue; }
                var img = _w?.Find(key)?.GetComponent<Image>();
                if (img == null) continue;
                float t = 0.5f + 0.5f * Mathf.Sin(now / _flashPeriod * 2f * Mathf.PI);
                img.color = Color.Lerp(_flashA, _flashB, t);
            }
        }

        // ---- status / ship / target -----------------------------------------------------------------------------------
        // Top-right block (land frame part003 1,116-58,291; sea frame 60,60-117,283), docked to the right edge: the
        // portrait square (972..1022, 2..62; the ship picture at sea), HP "110/110" red and SP blue bars at y 76 / 101
        // with heart / figure icons, money with the coin bag at y 133; at sea Hull red, Sail white, Sailors teal, SP blue,
        // cargo and money. The provisions box (935,18) warns when provisions run out.

        Text _levelText, _shipLevelText;
        Image _workFill;
        int _workExp, _workExpMax;

        /// <summary>The ship type (2011nnn) of the own ship: the entity model, its world-map twin 6011nnn, or the ship item.</summary>
        static int ShipPictureModel(Entity self, IDictionary<string, object> shipItem)
        {
            foreach (int m in new[] { EntityView.ModelOf(self), self.Int("ShipModel"), self.Int("S/Model"), UiText.Int(shipItem, "Model"), UiText.Int(shipItem, "S/Model") })
            {
                if (m > 2011000 && m < 2012000) return m;
                if (m > 6011000 && m < 6012000) return m - 4000000;
            }
            if (shipItem != null && shipItem.TryGetValue("Name", out var n) && int.TryParse(Convert.ToString(n, CultureInfo.InvariantCulture), out int k) && k > 2011000 && k < 2012000) return k;
            return 0;
        }
        int _shipPicModel = -1;

        /// <summary>The 44x44 window of the status frame (RectMask2D) with a 64x64 picture inside at the original offset.</summary>
        Image HolePic(RectTransform parent, string name)
        {
            var hole = UiKit.Node(parent, name + "Window", 75, 5, 44, 44);
            hole.gameObject.AddComponent<RectMask2D>();
            return Pic(hole, name, -9, -8, 64, 64, null);
        }

        /// <summary>The number in the black disc at the frame's lower left (level on land, the ship's level at sea; captures
        /// show "7" / "21" ashore and "0" at sea), yellow digits centred at local (88, 52).</summary>
        Text BadgeLabel(RectTransform parent)
        {
            var t = UiKit.Label(parent, 74, 43, 28, 18, "", 12, new Color32(255, 240, 0, 255), TextAnchor.MiddleCenter, "badge");
            t.raycastTarget = false;
            return t;
        }

        void BuildStatus()
        {
            _landStatus = Place("statusLand", 900, 0, 124, 180, true);
            // the character's face behind the frame's window: the 64x64 face picture (server Photo = the face id) drawn 1:1
            // with its top-left at the frame texture's origin -1,-3 and clipped to the window (part003 alpha hole 9..52 x
            // 121..164 = local 75..119 x 5..49): fitted pixel-exact on 95-v070-final/port-1024002-h12 (mean error 1.6)
            _face = HolePic(_landStatus, "face");
            Pic(_landStatus, "frame", 67, 0, 57, 175, P3(1, 116, 58, 291));
            _levelText = BadgeLabel(_landStatus);
            // control.ini [Other_00000564]: item_top 72, item_height 24; bars right-aligned on the frame at x 996
            _hp = new StretchBar(_landStatus, "hp", 96, 72, P3(238, 436, 462, 446));
            _sp = new StretchBar(_landStatus, "sp", 96, 96, P3(238, 472, 462, 482));
            var heart = Pic(_landStatus, "iconHp", 99, 72, 20, 18, P1(362, 6, 382, 24), true);
            var fig = Pic(_landStatus, "iconSp", 98, 93, 22, 25, P1(360, 28, 382, 53), true);
            var bag = Pic(_landStatus, "iconMoney", 99, 117, 23, 25, P3(119, 80, 142, 105), true);
            _money = new StatusFigure(_landStatus, "money", 88, 124);
            UiTooltip.Attach(heart, () => Tip("Other_00000566") ?? "<color=" + UiTooltip.Yellow + ">HP</color> " + _hp.Text);
            UiTooltip.Attach(fig, () => Tip("Other_00000567") ?? "<color=" + UiTooltip.Yellow + ">SP</color> " + _sp.Text);
            UiTooltip.Attach(bag, () => Tip("Other_00000569") ?? "<color=" + UiTooltip.Yellow + ">Money</color> " + _money.Text);

            _seaStatus = Place("statusSea", 900, 0, 124, 226, true);
            // at sea the window shows the ship picture interface/icon/2001nn (nn = ship type, 2011001 -> 200101), placed and
            // clipped like the face (61-encounter-fight: mean error 2.9)
            _portrait = HolePic(_seaStatus, "ship");
            Pic(_seaStatus, "frame", 67, 0, 57, 223, P3(60, 60, 117, 283));
            // the badge is the ship level S/Level (0.70 Suspend.ini [Other_000010520] "Current Ship Level ${S/Level}": the
            // highest of Maneuverability / Weapon / Structure levels, one ship level per 10; a starter boat is level 0)
            _shipLevelText = BadgeLabel(_seaStatus);
            _shipLevelText.raycastTarget = true;
            UiTooltip.Attach(_shipLevelText, () => Tip("Other_000010520") ?? "<color=" + UiTooltip.Yellow + ">Current Ship Level</color> " + _shipLevelText.text);
            // control.ini [Other_00000571]: item_top 68, item_height 19 (hull red, sail white, sailors green, SP blue)
            _sHull = new StretchBar(_seaStatus, "hull", 96, 68, P3(238, 436, 462, 446));
            _sSail = new StretchBar(_seaStatus, "sail", 96, 87, P3(238, 454, 462, 464));
            _sCrew = new StretchBar(_seaStatus, "crew", 96, 106, P3(238, 418, 462, 428));
            _sSp = new StretchBar(_seaStatus, "sp", 96, 125, P3(238, 472, 462, 482));
            var iHull = Pic(_seaStatus, "iconHull", 99, 64, 21, 20, P1(125, 0, 146, 20), true);
            var iSail = Pic(_seaStatus, "iconSail", 99, 83, 21, 21, P1(125, 24, 146, 45), true);
            var iCrew = Pic(_seaStatus, "iconCrew", 99, 102, 21, 23, P1(125, 48, 146, 71), true);
            Pic(_seaStatus, "iconSp", 99, 122, 20, 22, P1(360, 28, 382, 53));
            var iCargo = Pic(_seaStatus, "iconCargo", 99, 146, 21, 24, P1(125, 102, 146, 126), true);
            Pic(_seaStatus, "iconMoney", 99, 166, 23, 25, P3(119, 80, 142, 105));
            _sCargo = new StatusFigure(_seaStatus, "cargo", 88, 146);
            _sMoney = new StatusFigure(_seaStatus, "money", 88, 168);
            UiTooltip.Attach(iHull, () => Tip("Other_00000573") ?? "<color=" + UiTooltip.Yellow + ">Hull durability</color> " + _sHull.Text);
            UiTooltip.Attach(iSail, () => Tip("Other_00000575") ?? "<color=" + UiTooltip.Yellow + ">Sail durability</color> " + _sSail.Text);
            UiTooltip.Attach(iCrew, () => Tip("Other_00000577") ?? "<color=" + UiTooltip.Yellow + ">Sailors</color> " + _sCrew.Text);
            UiTooltip.Attach(iCargo, () => "<color=" + UiTooltip.Yellow + ">Cargo</color> " + _sCargo.Text);

            var prov = Place("provisions", 920, 3, 39, 35, true);
            _provisions = Pic(prov, "box", 0, 0, 39, 35, P1(840, 0, 879, 35), true);
            _provisions.color = new Color(1, 1, 1, 0.6f);
            UiTooltip.Attach(_provisions, "<color=" + UiTooltip.Yellow + ">Provision Insufficient</color>, please replenish as soon as possible...");
            // own buff icons: one row right of the minimap (RoleState.ini position -300,64, lineitem 8 left to right; the 0.70
            // captures put the first icon at x 186, y 64 of 1024x768, the countdown under each icon - audit 72 / 74.5)
            _selfBuffs = new BuffBar(Place("buffsSelf", 486, 0, 1, 1), "RoleState", 0, 0, "bar") { Owner = ProtocolConstants.SelfObjectId, OwnStride = true };
            // property state icons (objstate.ini statelist + the HP/SP recovery, poison, excite, PK slots): right to left from
            // the provisions icon's place, x = right edge - 104 - 35 n, y 3 (wn_3dwnd FUN_100f81f0)
            _stateIcons = new StateIconBar(Place("stateIcons", 1024, 0, 1, 1, true), 0);
        }

        BuffBar _selfBuffs, _targetBuffs;
        StateIconBar _stateIcons;
        readonly List<BuffBar> _teamBuffs = new List<BuffBar>();
        int _buffAsked;

        // Sea controls: sail level bar under the minimap (ship speed background 122,140-293,185, slow / speed-up arrows,
        // 4 sail segments, "Wind Power Level N", speed) and the two ammunition slots with red broadside reload bars
        // above the shortcut bar (part001 700,76-1021,113 at 530,682).
        void BuildSea()
        {
            _sailBar = Place("sailBar", 0, 172, 230, 50);
            Pic(_sailBar, "back", 2, 4, 171, 45, P3(122, 140, 293, 185));
            _segOn = P3(148, 90, 175, 116);
            _segOff = P3(205, 91, 231, 115);
            for (int i = 0; i < 4; i++) _sailSegs[i] = Pic(_sailBar, "seg" + i, 57 + 29 * i, 19, 27, 26, _segOff);
            var slow = UiKit.IconButton(_sailBar, 35, 20, 20, 24, P3(192, 227, 212, 251), () => SailStep(-1), "btnSlow");
            var fast = UiKit.IconButton(_sailBar, 174, 20, 20, 24, P3(215, 227, 235, 251), () => SailStep(+1), "btnFast");
            UiTooltip.Attach(slow, "<color=" + UiTooltip.Yellow + ">Slow-down Button</color>\nClick Slow-down Button to slow down.");
            UiTooltip.Attach(fast, "<color=" + UiTooltip.Yellow + ">Speed-up Button</color>\n<color=" + UiTooltip.Yellow + ">Click to sail faster. The ship has eight speeds.</color>");
            _dashes = Pic(_sailBar, "dash", 37, 49, 151, 2, P3(149, 81, 300, 83));
            _dashes.type = Image.Type.Filled; _dashes.fillMethod = Image.FillMethod.Horizontal; _dashes.fillOrigin = 0;
            _dashes.fillAmount = 0f;
            _windText = UiKit.Label(_sailBar, 110, 4, 120, 14, "", 11, new Color32(220, 215, 180, 255), TextAnchor.UpperLeft, "wind");
            _speedText = UiKit.Label(_sailBar, 30, 8, 40, 14, "0.0", 12, Color.white, TextAnchor.UpperLeft, "speed");
            Outline(_windText); Outline(_speedText);

            // docked like the shortcut bar it sits on (ControlPanel, right edge): at 4:3 the same x 530 (icons 636 / 714 as in
            // 103-final-checks b05), on a wide screen it stays over F7..F8 instead of drifting left of the bar
            _ammoBar = Place("ammo", 530, 682, 321, 37, true, true);
            Pic(_ammoBar, "back", 0, 0, 321, 37, P1(700, 76, 1021, 113));
            _reloadL = Pic(_ammoBar, "reloadL", 2, 21, 100, 9, UiStyle.White);
            _reloadR = Pic(_ammoBar, "reloadR", 219, 21, 100, 9, UiStyle.White);
            foreach (var r in new[] { _reloadL, _reloadR })
            {
                r.color = new Color(0.75f, 0.06f, 0.04f, 0.85f);
                r.type = Image.Type.Filled; r.fillMethod = Image.FillMethod.Horizontal;
            }
            _reloadR.fillOrigin = 1;
            _ammoIconL = Pic(_ammoBar, "ammoL", 105, 1, 34, 34, null, true);
            _ammoIconR = Pic(_ammoBar, "ammoR", 183, 1, 34, 34, null, true);
            _ammoL = UiKit.Label(_ammoBar, 105, 20, 34, 14, "", 12, Color.white, TextAnchor.UpperRight, "countL");
            _ammoR = UiKit.Label(_ammoBar, 183, 20, 34, 14, "", 12, Color.white, TextAnchor.UpperRight, "countR");
            Outline(_ammoL); Outline(_ammoR);
            string ammoTip = "<color=" + UiTooltip.Yellow + ">Cannon balls in use</color>\nLeft-click to choose another kind you have aboard";
            UiTooltip.Attach(_ammoIconL, ammoTip);
            UiTooltip.Attach(_ammoIconR, ammoTip);
            // the click the tip promises (Soldier96 2026-12-26: it did nothing): the next kind aboard on that side, the server's
            // NextAmmo L|R <kind> (ClientSession.SelectAmmunitionSide)
            _ammoIconL.gameObject.AddComponent<Button>().onClick.AddListener(() => NextAmmo(true));
            _ammoIconR.gameObject.AddComponent<Button>().onClick.AddListener(() => NextAmmo(false));
            UiTooltip.Attach(_reloadL, () => _reloadLEnd > Time.unscaledTime ? "Cannon Loading..." : "Cannon Loading Completed");
            UiTooltip.Attach(_reloadR, () => _reloadREnd > Time.unscaledTime ? "Cannon Loading..." : "Cannon Loading Completed");
        }

        // ---- Scripts (OpenVCO autopilot, Game/Captain.cs; Auto Navigate, Game/AutoNavigator.cs) ---------------------------
        // The 0.70 auto play button on the minimap frame (DlgMap.xml btnAutoPlay at 143,93, draw.ini btnAutoPlay_* on
        // AutoPlay_Cmd.tga) opens a dropdown (OpenVCO layout change: in 0.70 it opened dlgAutoPlay). On land: Farm, Trade
        // route..., Harvest..., Find NPC...; at sea: Auto navigate... (the port picker, Ctrl+N), Auto battle (the autopilot
        // sea battle, settings in the Autopilot window), Trade route...; a running script's row stays wherever you are.
        // "Settings" opens the Autopilot window (Ctrl+P), "Stop" ends the running script or voyage. While a script or an Auto
        // Navigate voyage or a Find NPC walk runs the button shows its pressed picture tinted green (amber while paused) and a
        // banner at the top centre (under the buff row) names it with its status, a Pause / Play button and a stop cross; a
        // click on the banner opens the window of that script (Play for a paused voyage or walk). The player's own orders
        // pause a script instead of ending it: it keeps its spot and progress and Play goes on where it was.
        static readonly Color32 ScriptOn = new Color32(120, 235, 120, 255), ScriptOff = new Color32(255, 255, 255, 255);
        Button _apMain, _apStop, _apFarm, _apFindNpc, _apNav;
        Text _apFindNpcText, _apNavText;
        /// <summary>Where a dropdown row is offered: 0 everywhere, 1 on land, 2 at sea (a running script's row always).</summary>
        readonly List<(RectTransform row, int where, OpenVCO.Bots.Autopilot.AutopilotMode mode)> _apPlaces = new List<(RectTransform, int, OpenVCO.Bots.Autopilot.AutopilotMode)>();
        RectTransform _apRule;
        readonly List<RectTransform> _apRows = new List<RectTransform>();
        const float BannerY = 92f;
        Text _apStatus;
        RectTransform _apRoot, _apMenu, _apBanner;
        Image _apMainImage;
        Sprite _apUpSprite, _apDownSprite;
        int _apMainState = -1;
        static readonly Color ScriptButtonOn = new Color(0.55f, 1f, 0.55f, 1f), ScriptButtonPaused = new Color(1f, 0.80f, 0.40f, 1f);
        static readonly Color32 ScriptPausedText = new Color32(255, 205, 110, 255);
        static readonly Color BannerBackOn = new Color(0.04f, 0.18f, 0.06f, 0.85f), BannerBackPaused = new Color(0.26f, 0.16f, 0.02f, 0.88f);
        static readonly Color32 BannerTextOn = new Color32(170, 255, 170, 255), BannerTextPaused = new Color32(255, 214, 130, 255);
        Button _apPause;
        Text _apPauseText;
        Image _apBannerBack;
        int _apBannerLook = -1;
        readonly List<(Text text, OpenVCO.Bots.Autopilot.AutopilotMode mode, string caption)> _apItems = new List<(Text, OpenVCO.Bots.Autopilot.AutopilotMode, string)>();
        float _apNextText;

        static string ScriptName(OpenVCO.Bots.Autopilot.AutopilotMode m) => m switch
        {
            OpenVCO.Bots.Autopilot.AutopilotMode.Farm => "Farm",
            OpenVCO.Bots.Autopilot.AutopilotMode.SeaBattle => "Auto battle",
            OpenVCO.Bots.Autopilot.AutopilotMode.TradeRoute => "Trade route",
            OpenVCO.Bots.Autopilot.AutopilotMode.Harvest => "Harvest",
            _ => "",
        };

        // the sail bar at its 0.70 spot (y 172, just under the ribbon's gold edge at 166); on land the Find NPC rows there
        const float SailBarY = 172f, FindLandY = 170f;
        bool? _layoutSea;

        /// <summary>The column under the minimap: at sea the sail bar under the ribbon; on land the Find NPC rows (Cancel /
        /// Resume and the walk status) right under the ribbon.</summary>
        void LayoutUnderMap(bool atSea)
        {
            if (_layoutSea == atSea) return;
            _layoutSea = atSea;
            float sailY = SailBarY;                                     // the sail bar's picture ends 51 px down (the dashes)
            float rowY = atSea ? sailY + 53f : FindLandY;
            if (_sailBar != null) _sailBar.anchoredPosition = new Vector2(_sailBar.anchoredPosition.x, -sailY);
            if (_findRoot != null) _findRoot.anchoredPosition = new Vector2(_findRoot.anchoredPosition.x, -rowY);
        }

        void BuildAutopilot()
        {
            // the 0.70 auto play button on the minimap frame; a stand-in button at its spot when the XML has none
            var main = _w.Find("btnAutoPlay");
            _apMain = main != null ? main.GetComponent<Button>() : null;
            if (_apMain == null)
            {
                var map = _w.Find("dlgMap");
                _apMain = UiKit.Button(map != null ? map : _w.transform, 143, 93, 27, 30, "A", ToggleScriptMenu, "btnAutoPlay");
            }
            else _w.On("btnAutoPlay", ToggleScriptMenu);
            _apMainImage = _apMain.targetGraphic as Image;
            _apUpSprite = _apMainImage != null ? _apMainImage.sprite : null;
            _apDownSprite = _apMain.transition == Selectable.Transition.SpriteSwap ? _apMain.spriteState.pressedSprite : null;
            UiTooltip.Attach(_apMain, () => ActiveScript != BannerScript.None
                ? "<color=" + UiTooltip.Yellow + ">" + ScriptHead(ScriptPaused, ActiveScriptName) + "</color>\nClick for the script list (Stop is at the bottom)."
                : "<color=" + UiTooltip.Yellow + ">Auto play</color>\nFarm, auto navigate, auto battle, trade routes and harvesting run by themselves.\n"
                    + string.Format(OpenVCO.Core.Loc.Tr("Settings: {0}, routes: {1}, auto navigate: {2}, Find NPC: {3}"), KeyName("Ctrl+P"), KeyName("Ctrl+R"), KeyName("Ctrl+N"), KeyName("Ctrl+J")));

            // the dropdown's own layer over the whole HUD (it is moved to the button when it opens: PlaceScriptMenu)
            _apRoot = Place("autopilot", 0, 0, 0, 0);
            _apRoot.anchorMin = Vector2.zero;
            _apRoot.anchorMax = Vector2.one;
            _apRoot.pivot = new Vector2(0.5f, 0.5f);
            _apRoot.offsetMin = _apRoot.offsetMax = Vector2.zero;

            // dropdown from the button: a 0.70 list box (dark well, gold rim), rows that light up under the mouse, a rule
            // before Settings; the box shrinks to the rows shown (LayoutScriptMenu)
            const float rowH = 20f, menuW = 150f;
            _apMenu = UiKit.Node(_apRoot, "scriptMenu", 0, 0, menuW, rowH * 7 + 6);
            ScriptUi.Box(_apMenu, new Color(0.05f, 0.06f, 0.09f, 0.94f), true);
            float y = 3;
            Button Row(string caption, OpenVCO.Bots.Autopilot.AutopilotMode mode, Action click, string name, string tip, int where = 0)
            {
                var b = UiKit.Button(_apMenu, 3, y, menuW - 6, rowH - 2, caption, () => { click(); _apMenu.gameObject.SetActive(false); }, name);
                var face = b.GetComponent<Image>();
                face.sprite = UiStyle.White;
                face.type = Image.Type.Simple;
                face.color = Color.white;
                b.transition = Selectable.Transition.ColorTint;
                b.colors = new ColorBlock
                {
                    normalColor = new Color(1f, 1f, 1f, 0f), highlightedColor = new Color(0.85f, 0.65f, 0.30f, 0.35f),
                    pressedColor = new Color(0.85f, 0.65f, 0.30f, 0.55f), selectedColor = new Color(1f, 1f, 1f, 0f),
                    disabledColor = new Color(1f, 1f, 1f, 0f), colorMultiplier = 1f, fadeDuration = 0.05f,
                };
                var t = b.GetComponentInChildren<Text>();
                t.fontSize = 12;
                t.alignment = TextAnchor.MiddleLeft;
                _apRows.Add((RectTransform)b.transform);
                if (tip != null) UiTooltip.Attach(b, tip);
                if (mode != OpenVCO.Bots.Autopilot.AutopilotMode.Off) _apItems.Add((t, mode, caption));
                if (where != 0) _apPlaces.Add(((RectTransform)b.transform, where, mode));
                _w.Add(name, (RectTransform)b.transform);
                y += rowH;
                return b;
            }
            _apFarm = Row("  Farm", OpenVCO.Bots.Autopilot.AutopilotMode.Farm, () =>
            {
                if (Captain.Instance.Mode == OpenVCO.Bots.Autopilot.AutopilotMode.Farm) Captain.Instance.TogglePause();
                else Captain.Instance.StartFarm();
            }, "btnAutoFarm", "<color=" + UiTooltip.Yellow + ">Farm</color>\nFights the monsters around where you stand, by the Autopilot settings\n(level window, potions, rest, retreat, loot).", 1);
            // Auto Navigate (was its own button under the sail bar): on the high seas it opens the port picker; while sailing the
            // row cancels, after a stop it resumes (AutoNavigator.Primary, also Ctrl+N)
            _apNav = Row("  Auto navigate...", OpenVCO.Bots.Autopilot.AutopilotMode.Off, () =>
            {
                // while sailing the row pauses the voyage, while paused it sails on (Primary), else the port picker
                if (AutoNavigator.Instance.Sailing) AutoNavigator.Instance.Pause();
                else AutoNavigator.Instance.Primary();
            }, "btnAutoNavigate",
                "<color=" + UiTooltip.Yellow + ">Auto navigate</color>, Shortcut Key <color=" + UiTooltip.Green + ">Ctrl+N</color>\nOn the high seas: choose a port, the ship sails there and docks.\nIt pauses at once on pirates, a hit or your own orders.", 2);
            _apNavText = _apNav.GetComponentInChildren<Text>();
            Row("  Auto battle", OpenVCO.Bots.Autopilot.AutopilotMode.SeaBattle, () =>
            {
                if (Captain.Instance.Mode == OpenVCO.Bots.Autopilot.AutopilotMode.SeaBattle) Captain.Instance.TogglePause();
                else Captain.Instance.StartSeaBattle();
            }, "btnAutoSea", "<color=" + UiTooltip.Yellow + ">Auto battle</color>\nAt sea: hunts and fights the ships the Autopilot settings allow\n(targets, strategy, retreat: Settings...).", 2);
            Row("  Trade route...", OpenVCO.Bots.Autopilot.AutopilotMode.TradeRoute, () =>
            {
                if (Captain.Instance.Mode == OpenVCO.Bots.Autopilot.AutopilotMode.TradeRoute) Captain.Instance.TogglePause();
                else Ui.Panel<TradeRoutesPanel>().Show();
            }, "btnTradeRoutes",
                "<color=" + UiTooltip.Yellow + ">Trade routes</color>, Shortcut Key <color=" + UiTooltip.Green + ">Ctrl+R</color>\nPorts, goods to buy and sell, carrying quests; the captain sails them.");
            Row("  Harvest...", OpenVCO.Bots.Autopilot.AutopilotMode.Harvest, () =>
            {
                if (Captain.Instance.Mode == OpenVCO.Bots.Autopilot.AutopilotMode.Harvest) Captain.Instance.TogglePause();
                else Ui.Panel<HarvestPanel>().Show();
            }, "btnHarvest",
                "<color=" + UiTooltip.Yellow + ">Harvest</color>\nChoose a mine, wood, field or fishing ground: you work it (in a field you pick\nwild seeds, sow them and harvest the ripe plants), store a full bag\nin the warehouse, replace worn-out tools, and go on until you stop.", 1);
            // Find NPC (Game/NpcFinderController.cs) lives here too: on land it opens the NPC chooser; while a walk runs the row
            // pauses it, while paused it walks on. The Cancel / Resume buttons and the status line under the sail-bar spot stay
            // while a walk is on.
            _apFindNpc = Row("  Find NPC...", OpenVCO.Bots.Autopilot.AutopilotMode.Off, () =>
            {
                if (NpcFinderController.Instance.Walking) NpcFinderController.Instance.Pause();
                else NpcFinderController.Instance.Primary();
            }, "btnScriptFindNpc",
                "<color=" + UiTooltip.Yellow + ">Find NPC</color>, Shortcut Key <color=" + UiTooltip.Green + ">Ctrl+J</color>\nOn land: choose anyone in this city, its port, suburbs and houses;\nyou walk there and the dialogue opens. Pauses when you are attacked or move yourself.", 1);
            _apFindNpcText = _apFindNpc.GetComponentInChildren<Text>();
            _apRule = UiKit.Image(_apMenu, "rule", 6, 0, menuW - 12, 1, UiStyle.White, ScriptUi.Rule).rectTransform;
            _apRows.Add(_apRule);
            Row("  Settings...", OpenVCO.Bots.Autopilot.AutopilotMode.Off, () => Ui.Panel<AutopilotPanel>().Show(), "btnAutopilot",
                "<color=" + UiTooltip.Yellow + ">Autopilot settings</color>, Shortcut Key <color=" + UiTooltip.Green + ">Ctrl+P</color>\nTargets, potions, retreat, strategy.");
            _apStop = Row("  Stop script", OpenVCO.Bots.Autopilot.AutopilotMode.Off, StopScript, "btnAutopilotStop", null);
            _apMenu.gameObject.SetActive(false);
            LayoutScriptMenu();

            // running-script banner, top centre
            // The banner sits top centre at any screen width; its width follows the text (FitScriptBanner) up to 60 % of the
            // screen, longer statuses end in "..." and show whole in the tooltip; one line, Pause / Play and the x always free on
            // the right (the text stops BannerPadRight short of the edge). Green while the script runs, amber while paused.
            // under the target frame (BuildTarget: top centre, 90 high with the name plate), so a chosen target never covers it
            _apBanner = Place("scriptBanner", 312, BannerY, 400, 22);
            _apBanner.anchorMin = _apBanner.anchorMax = new Vector2(0.5f, 1f);
            _apBanner.pivot = new Vector2(0.5f, 1f);
            _apBanner.anchoredPosition = new Vector2(0, -BannerY);
            _apBannerBack = UiKit.Image(_apBanner, "back", 0, 0, 400, 22, null, BannerBackOn, false);
            Stretch(_apBannerBack.rectTransform, 0, 0);
            _apStatus = UiKit.Label(_apBanner, 8, 0, 340, 22, "", 12, BannerTextOn, TextAnchor.MiddleCenter, "lblAutopilot");
            Stretch(_apStatus.rectTransform, BannerPadLeft, BannerPadRight);
            _apStatus.horizontalOverflow = HorizontalWrapMode.Overflow;   // measured and cut by hand: never wraps to a second line
            _apStatus.verticalOverflow = VerticalWrapMode.Truncate;
            _apStatus.resizeTextForBestFit = false;
            Outline(_apStatus);
            UiTooltip.Attach(_apStatus, () => "<color=" + UiTooltip.Yellow + ">" + Escape(_apStatusFull) + "</color>"
                + (ScriptPaused && PauseReason.Length > 0 ? "\n" + Escape(PauseReason) : "")
                + (Captain.Instance.Running ? "\nClick to open the script's window." : ScriptPaused ? "\nClick to go on." : ""));
            var open = _apStatus.gameObject.AddComponent<Button>();
            open.transition = Selectable.Transition.None;
            open.onClick.AddListener(() =>
            {
                if (!Captain.Instance.Running) { if (ScriptPaused) TogglePauseScript(); }
                else if (Captain.Instance.Mode == OpenVCO.Bots.Autopilot.AutopilotMode.TradeRoute) Ui.Panel<TradeRoutesPanel>().Show();
                else if (Captain.Instance.Mode == OpenVCO.Bots.Autopilot.AutopilotMode.Harvest) Ui.Panel<HarvestPanel>().Show();
                else Ui.Panel<AutopilotPanel>().Show();
            });
            // Pause / Play left of the cross: "||" while the script runs, a play arrow while it is paused
            _apPause = UiKit.Button(_apBanner, 352, 2, 20, 18, "||", TogglePauseScript, "btnScriptBannerPause");
            {
                var prt = (RectTransform)_apPause.transform;
                prt.anchorMin = prt.anchorMax = new Vector2(1f, 1f);
                prt.pivot = new Vector2(1f, 1f);
                prt.anchoredPosition = new Vector2(-28, -2);
            }
            _apPauseText = _apPause.GetComponentInChildren<Text>();
            _apPauseText.fontSize = 11;
            UiTooltip.Attach(_apPause, () => ScriptPaused
                ? "<color=" + UiTooltip.Yellow + ">Play</color>\nGo on with " + ActiveScriptName + " where it was."
                : "<color=" + UiTooltip.Yellow + ">Pause</color>\n" + ActiveScriptName + " waits; its settings and progress stay.");
            var cross = UiKit.Button(_apBanner, 376, 2, 20, 18, "x", StopScript, "btnScriptBannerStop");
            {
                var crt = (RectTransform)cross.transform;
                crt.anchorMin = crt.anchorMax = new Vector2(1f, 1f);
                crt.pivot = new Vector2(1f, 1f);
                crt.anchoredPosition = new Vector2(-4, -2);
            }
            cross.GetComponentInChildren<Text>().fontSize = 11;
            UiTooltip.Attach(cross, "<color=" + UiTooltip.Yellow + ">Stop the script</color>");
            _apBanner.gameObject.SetActive(false);
        }

        /// <summary>An Auto Navigate voyage under way or stopped at sea (shown as a script when no autopilot script runs).</summary>
        bool NavActive
        {
            get
            {
                var nav = AutoNavigator.Instance;
                return AutoNavigator.OptionOn && !Captain.Instance.Running && (nav.Sailing || nav.Stopped && AutoNavigator.AtSea(Client));
            }
        }

        /// <summary>A Find NPC walk under way or paused on land (shown as a script when no other one runs).</summary>
        bool FindActive
        {
            get
            {
                var find = NpcFinderController.Instance;
                return NpcFinderController.OptionOn && (find.Walking || find.Stopped && NpcFinderController.OnLand(Client));
            }
        }

        enum BannerScript { None, Captain, Navigate, FindNpc, Journal }

        BannerScript ActiveScript => Captain.Instance.Running ? BannerScript.Captain :
            NpcFinderController.Instance.JourneyTarget != null ? BannerScript.Journal :
            NavActive ? BannerScript.Navigate : FindActive ? BannerScript.FindNpc : BannerScript.None;

        string ActiveScriptName => ActiveScript switch
        {
            BannerScript.Captain => ScriptName(Captain.Instance.Mode),
            BannerScript.Navigate => "Auto navigate",
            BannerScript.Journal => "Auto path",
            BannerScript.FindNpc => "Find NPC",
            _ => "",
        };

        /// <summary>The banner's first words, in the chosen language: put together from pieces, no table would know the whole line.</summary>
        static string KeyName(string keys) => "<color=" + UiTooltip.Green + ">" + keys + "</color>";

        static string ScriptHead(bool paused, string name)
            => string.Format(OpenVCO.Core.Loc.Tr(paused ? "Paused: {0}" : "Script running: {0}"), OpenVCO.Core.Loc.Tr(name));

        /// <summary>The shown script is paused (the player's own order, a stop on the way, or Pause): Play goes on.</summary>
        bool ScriptPaused => ActiveScript switch
        {
            BannerScript.Captain => Captain.Instance.Paused,
            BannerScript.Navigate => !AutoNavigator.Instance.Sailing,
            BannerScript.Journal => NpcFinderController.Instance.JourneyPaused,
            BannerScript.FindNpc => !NpcFinderController.Instance.Walking,
            _ => false,
        };

        string PauseReason => ActiveScript switch
        {
            BannerScript.Captain => Captain.Instance.Pilot?.PauseReason ?? "",
            BannerScript.Navigate => AutoNavigator.Instance.Pilot?.Reason ?? "",
            BannerScript.Journal => "Travelling to " + NpcFinderController.Instance.JourneyTarget,
            BannerScript.FindNpc => NpcFinderController.Instance.Finder?.Reason ?? "",
            _ => "",
        };

        /// <summary>The banner's Pause / Play: pauses the shown script, or goes on with it where it was.</summary>
        void TogglePauseScript()
        {
            switch (ActiveScript)
            {
                case BannerScript.Journal: NpcFinderController.Instance.ToggleJourneyPause(); break;
                case BannerScript.Captain: Captain.Instance.TogglePause(); break;
                case BannerScript.Navigate:
                    if (AutoNavigator.Instance.Sailing) AutoNavigator.Instance.Pause();
                    else AutoNavigator.Instance.Resume();
                    break;
                case BannerScript.FindNpc:
                    if (NpcFinderController.Instance.Walking) NpcFinderController.Instance.Pause();
                    else NpcFinderController.Instance.Resume();
                    break;
            }
            _apNextText = 0f;   // the banner shows the new state at once
        }

        /// <summary>The Stop row and the banner's cross: ends the running (or paused) autopilot script, else the Auto Navigate
        /// voyage, else the Find NPC walk.</summary>
        void StopScript()
        {
            switch (ActiveScript)
            {
                case BannerScript.Journal: NpcFinderController.Instance.StopJourney(); break;
                case BannerScript.Captain: Captain.Instance.Stop(); break;
                case BannerScript.Navigate: AutoNavigator.Instance.Cancel(); break;
                case BannerScript.FindNpc: NpcFinderController.Instance.Cancel(); break;
                default: AutoNavigator.Instance.Cancel(); break;
            }
        }

        void ToggleScriptMenu()
        {
            bool open = !_apMenu.gameObject.activeSelf;
            _apMenu.gameObject.SetActive(open);
            if (!open) return;
            _apRoot.SetAsLastSibling();
            PlaceScriptMenu();
        }

        /// <summary>
        /// Puts the open dropdown under the auto play button, left edges lined up; where that would leave the screen it opens
        /// to the button's left (right edges lined up) or above it, and it never leaves the HUD's rect.
        /// </summary>
        void PlaceScriptMenu()
        {
            var btn = (RectTransform)_apMain.transform;
            btn.GetWorldCorners(_corners);
            Vector2 bl = _apRoot.InverseTransformPoint(_corners[0]), tr = _apRoot.InverseTransformPoint(_corners[2]);
            var area = _apRoot.rect;
            float w = _apMenu.sizeDelta.x, h = _apMenu.sizeDelta.y;
            float x = bl.x, top = bl.y - 2f;
            if (x + w > area.xMax) x = tr.x - w;
            if (top - h < area.yMin) top = tr.y + 2f + h;
            x = Mathf.Clamp(x, area.xMin, Mathf.Max(area.xMin, area.xMax - w));
            top = Mathf.Clamp(top, Mathf.Min(area.yMax, area.yMin + h), area.yMax);
            _apMenu.pivot = new Vector2(0f, 1f);
            var p = new Vector3(Mathf.Round(x), Mathf.Round(top), 0f);
            if ((_apMenu.localPosition - p).sqrMagnitude > 0.01f) _apMenu.localPosition = p;
        }

        void TickAutopilot(bool atSea)
        {
            if (_apRoot == null) return;
            var cap = Captain.Instance;
            var nav = AutoNavigator.Instance;
            bool scriptRunning = cap.Running;
            bool navActive = NavActive, navSailing = navActive && nav.Sailing;
            var shown = ActiveScript;
            bool running = shown != BannerScript.None;
            bool paused = running && ScriptPaused;
            bool relayout = false;
            if (_apStop.gameObject.activeSelf != running) { _apStop.gameObject.SetActive(running); relayout = true; }
            if (_apBanner.gameObject.activeSelf != running) _apBanner.gameObject.SetActive(running);
            string name = ActiveScriptName;
            // the button shows its pressed picture while its list is open and, tinted green (amber when paused), while a
            // script runs
            int state = (running ? 2 : 0) | (_apMenu.gameObject.activeSelf ? 1 : 0) | (paused ? 4 : 0);
            if (state != _apMainState && _apMainImage != null)
            {
                _apMainState = state;
                if (_apDownSprite != null) _apMainImage.sprite = state != 0 ? _apDownSprite : _apUpSprite;
                _apMainImage.color = running ? (paused ? ScriptButtonPaused : ScriptButtonOn) : Color.white;
            }
            // the banner's look: green while running, amber while paused; the button shows what a click does
            int look = running ? (paused ? 1 : 0) : -1;
            if (look != _apBannerLook && running)
            {
                _apBannerLook = look;
                _apBannerBack.color = paused ? BannerBackPaused : BannerBackOn;
                _apStatus.color = paused ? BannerTextPaused : BannerTextOn;
                _apPauseText.text = paused ? ">" : "||";   // the UI font has no play triangle
                _apNextText = 0f;
            }
            // land rows (Farm, Harvest, Find NPC) at sea and sea rows (Auto navigate, Auto battle) on land step out of the
            // list; the row of a script that is running stays so it can be seen and stopped
            foreach (var (row, where, mode) in _apPlaces)
            {
                bool here = (where == 2) == atSea || (scriptRunning && mode != OpenVCO.Bots.Autopilot.AutopilotMode.Off && cap.Mode == mode);
                if (row == (RectTransform)_apFindNpc.transform) here &= NpcFinderController.OptionOn;
                if (row == (RectTransform)_apNav.transform) here = AutoNavigator.OptionOn && (atSea || navActive);
                if (row.gameObject.activeSelf != here) { row.gameObject.SetActive(here); relayout = true; }
            }
            if (relayout) LayoutScriptMenu();
            if (_apMenu.gameObject.activeSelf) PlaceScriptMenu();
            {
                var find = NpcFinderController.Instance;
                bool findOn = NpcFinderController.OptionOn, findLand = NpcFinderController.OnLand(Client);
                bool findActive = findOn && (find.Walking || (find.Stopped && findLand));
                _apFindNpc.interactable = findLand || findActive;
                string fc = find.Walking ? "> Find NPC  (running)" : find.Stopped && findLand ? "> Find NPC  (paused)" : "  Find NPC...";
                if (_apFindNpcText.text != fc) _apFindNpcText.text = fc;
                // the row is flat (no button face), so a row that cannot be used now is shown dim
                Color fcol = findActive ? (Color)(find.Walking ? ScriptOn : ScriptPausedText) : _apFindNpc.interactable ? (Color)ScriptOff : UiStyle.TextDim;
                if (_apFindNpcText.color != fcol) _apFindNpcText.color = fcol;
            }
            if (_apNav.gameObject.activeSelf)
            {
                // the picker opens on the high seas only (1000001-1000003), not offshore or in a battle scene
                _apNav.interactable = navActive || AutoNavigator.OnHighSeas(Client);
                string nc = navSailing ? "> Auto navigate  (running)" : navActive ? "> Auto navigate  (paused)" : "  Auto navigate...";
                if (_apNavText.text != nc) _apNavText.text = nc;
                Color ncol = navActive ? (Color)(navSailing ? ScriptOn : ScriptPausedText) : _apNav.interactable ? (Color)ScriptOff : UiStyle.TextDim;
                if (_apNavText.color != ncol) _apNavText.color = ncol;
            }
            foreach (var (text, mode, caption) in _apItems)
            {
                bool on = scriptRunning && cap.Mode == mode;
                bool off = on && cap.Paused;
                string c = on ? "> " + caption.TrimStart().TrimEnd('.') + (off ? "  (paused)" : "  (running)") : caption;
                if (text.text != c) { text.text = c; text.color = off ? ScriptPausedText : on ? ScriptOn : ScriptOff; }
            }
            if (Time.unscaledTime < _apNextText) return;
            _apNextText = Time.unscaledTime + 0.5f;
            string head = ScriptHead(paused, name);
            switch (shown)
            {
                case BannerScript.Journal: FitScriptBanner(head, NpcFinderController.Instance.JourneyTarget); break;
                case BannerScript.Captain: FitScriptBanner(head, OpenVCO.Core.Loc.Tr(cap.Status ?? "")); break;
                case BannerScript.Navigate:
                {
                    var dest = nav.Pilot?.Destination;
                    string to = dest != null ? OpenVCO.Core.Loc.Tr(dest.Name) : "";
                    if (navSailing && dest != null && nav.Estimate(dest, out float eta) >= 0 && eta >= 0)
                        to = string.Format(OpenVCO.Core.Loc.Tr("to {0}, about {1} left"), to, OpenVCO.Core.Loc.Tr(OpenVCO.Bots.Navigation.VoyagePilot.Eta(eta)));
                    FitScriptBanner(head, to);
                    break;
                }
                case BannerScript.FindNpc:
                {
                    var target = NpcFinderController.Instance.Finder?.Target;
                    FitScriptBanner(head, target != null ? target.Shown : "");
                    break;
                }
                default: FitScriptBanner("", ""); break;
            }
        }

        /// <summary>Stacks the rows of the Scripts dropdown that are shown (Find NPC and Stop come and go) and fits the box.</summary>
        void LayoutScriptMenu()
        {
            if (_apMenu == null) return;
            float y = 3;
            foreach (var row in _apRows)
            {
                if (!row.gameObject.activeSelf) continue;
                bool rule = row == _apRule;
                row.anchoredPosition = new Vector2(row.anchoredPosition.x, -(y + (rule ? 2 : 0)));
                y += rule ? 5 : 20;
            }
            _apMenu.sizeDelta = new Vector2(_apMenu.sizeDelta.x, y + 3);
        }

        // the text keeps clear of Pause / Play (20 px at -28) and the cross (20 px at -4): 52 px on the right
        const float BannerPadLeft = 10f, BannerPadRight = 54f, BannerMinWidth = 240f, BannerMaxShare = 0.6f;
        string _apStatusFull = "";
        string _apFitText;
        float _apFitWidth;

        static void Stretch(RectTransform rt, float left, float right)
        {
            rt.anchorMin = new Vector2(0f, 0f);
            rt.anchorMax = new Vector2(1f, 1f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.offsetMin = new Vector2(left, 0f);
            rt.offsetMax = new Vector2(-right, 0f);
        }

        static float TextWidth(Text label, string s)
            => label.cachedTextGeneratorForLayout.GetPreferredWidth(s, label.GetGenerationSettings(Vector2.zero)) / Mathf.Max(0.01f, label.pixelsPerUnit);

        float BannerTextWidth(string s) => TextWidth(_apStatus, s);

        /// <summary>The longest start of <paramref name="cut"/> that fits in <paramref name="room"/> after <paramref name="keep"/>, with "..." (escaped).</summary>
        static string Ellipsize(Text label, string keep, string cut, float room)
        {
            string whole = Escape(keep + cut);
            if (TextWidth(label, whole) <= room) return whole;
            int lo = 0, hi = cut.Length;
            while (lo < hi)
            {
                int mid = (lo + hi + 1) / 2;
                if (TextWidth(label, Escape(keep + cut.Substring(0, mid).TrimEnd() + "...")) <= room) lo = mid; else hi = mid - 1;
            }
            return Escape(keep + cut.Substring(0, lo).TrimEnd() + "...");
        }

        /// <summary>
        /// Sizes the running-script banner to its text: as wide as "head - status" needs (at least BannerMinWidth), at most
        /// BannerMaxShare of the screen; beyond that the status is cut with "..." (the tooltip has the whole line). Single line.
        /// </summary>
        void FitScriptBanner(string head, string status)
        {
            string full = status.Length > 0 ? head + " - " + status : head;
            var parent = (RectTransform)_apBanner.parent;
            float maxWidth = Mathf.Max(BannerMinWidth, parent.rect.width * BannerMaxShare);
            if (full == _apFitText && Mathf.Approximately(maxWidth, _apFitWidth)) return;
            _apFitText = full;
            _apFitWidth = maxWidth;
            _apStatusFull = full;
            float room = maxWidth - BannerPadLeft - BannerPadRight;
            // the status is cut first ("Script running: Harvest - Harvesting at the ..."), the head only when even it is too long
            string shown = status.Length > 0 ? Ellipsize(_apStatus, head + " - ", status, room) : Ellipsize(_apStatus, "", head, room);
            if (BannerTextWidth(shown) > room) shown = Ellipsize(_apStatus, "", full, room);
            _apStatus.text = shown;
            float width = Mathf.Clamp(BannerTextWidth(shown) + BannerPadLeft + BannerPadRight + 4f, BannerMinWidth, maxWidth);
            _apBanner.sizeDelta = new Vector2(Mathf.Round(width), _apBanner.sizeDelta.y);
        }

        // ---- Find NPC (OpenVCO feature, Game/NpcFinderController.cs) ------------------------------------------------------
        // On land in the sail-bar spot (the sail bar shows only at sea): one original btn_custom_1 button "Find NPC" (hidden
        // at sea and with the game option off); while walking it reads "Cancel"; after a stop (attacked, the player's own
        // order, a failed scene change, death) "Resume" + "Cancel". The status line under it names the NPC, his scene and
        // the distance left; a click on it cancels.
        Button _findMain, _findCancel;
        Text _findMainText, _findStatus;
        string _findStatusFull = "";
        RectTransform _findRoot;
        float _findNextText;

        void BuildFindNpc()
        {
            _findRoot = Place("findNpc", 6, 226, 420, 42);
            _findMain = UiKit.Button(_findRoot, 0, 0, 77, 22, "Find NPC", () => NpcFinderController.Instance.Primary(), "btnFindNpc");
            _findMainText = _findMain.GetComponentInChildren<Text>();
            _findMainText.fontSize = 11;
            UiTooltip.Attach(_findMain, () => NpcFinderController.Instance.Walking ? "<color=" + UiTooltip.Yellow + ">Cancel Find NPC</color>"
                : NpcFinderController.Instance.Stopped ? "<color=" + UiTooltip.Yellow + ">Resume Find NPC</color>\nWalks on to " + (NpcFinderController.Instance.Finder?.Target?.Shown ?? "the NPC")
                : "<color=" + UiTooltip.Yellow + ">Find NPC</color>, Shortcut Key <color=" + UiTooltip.Green + ">Ctrl+J</color>\nChoose anyone in this city, its port, suburbs and houses:\nyou walk there and the dialogue opens.\nIt stops at once when you are attacked or move yourself.");
            _findCancel = UiKit.Button(_findRoot, 83, 0, 66, 22, "Cancel", () => NpcFinderController.Instance.Cancel(), "btnFindNpcCancel");
            _findStatus = UiKit.Label(_findRoot, 0, 25, 420, 16, "", 12, new Color32(240, 220, 120, 255), TextAnchor.MiddleLeft, "lblFindNpc");
            _findStatus.horizontalOverflow = HorizontalWrapMode.Overflow;   // one line, cut with "..." to its 420 px (TickFindNpc)
            _findStatus.verticalOverflow = VerticalWrapMode.Truncate;
            Outline(_findStatus);
            UiTooltip.Attach(_findStatus, () => _findStatusFull.Length > 0 ? "<color=" + UiTooltip.Yellow + ">" + Escape(_findStatusFull) + "</color>" : "");
            var statusButton = _findStatus.gameObject.AddComponent<Button>();
            statusButton.transition = Selectable.Transition.None;
            statusButton.onClick.AddListener(() => { if (NpcFinderController.Instance.Walking) NpcFinderController.Instance.Cancel(); });
            _w.Add("btnFindNpc", (RectTransform)_findMain.transform);
            _w.Add("btnFindNpcCancel", (RectTransform)_findCancel.transform);
            _findRoot.gameObject.SetActive(false);
        }

        /// <summary>True when an open window (not the HUD) overlaps the HUD piece on screen.</summary>
        bool UnderWindow(RectTransform piece)
        {
            if (piece == null) return false;
            var mine = WorldRect(piece);
            foreach (var w in VcoUi.OpenWindows.Values)
            {
                if (w == null || w == _w || !w.gameObject.activeInHierarchy) continue;
                var g = w.GetComponent<CanvasGroup>();
                if (g != null && g.alpha <= 0.01f) continue;
                if (WorldRect((RectTransform)w.transform).Overlaps(mine)) return true;
            }
            return false;
        }

        static readonly Vector3[] _corners = new Vector3[4];

        static Rect WorldRect(RectTransform rt)
        {
            rt.GetWorldCorners(_corners);
            return Rect.MinMaxRect(_corners[0].x, _corners[0].y, _corners[2].x, _corners[2].y);
        }

        void TickFindNpc(GameClient c)
        {
            if (_findRoot == null) return;
            var find = NpcFinderController.Instance;
            bool on = NpcFinderController.OptionOn, land = NpcFinderController.OnLand(c);
            bool walking = on && find.Walking, stopped = on && find.Stopped && land;
            bool offer = on && land && !walking && !stopped;
            string line = on ? find.StatusLine : "";
            // not under the NPC dialogue (it opens on arrival in the same corner; its parchment is see-through)
            bool show = land && (walking || stopped || line.Length > 0) && !Ui.Panel<NpcDialogPanel>().IsOpen && !UnderWindow((RectTransform)_findMain.transform);
            if (_findRoot.gameObject.activeSelf != show) _findRoot.gameObject.SetActive(show);
            if (!show) return;
            // the idle "Find NPC" offer moved into the Scripts dropdown; Cancel / Resume stay here while a walk is on
            _findMain.gameObject.SetActive(walking || stopped);
            _findMainText.text = walking ? "Cancel" : stopped ? "Resume" : "Find NPC";
            _findCancel.gameObject.SetActive(stopped);
            if (Time.unscaledTime >= _findNextText || line.Length == 0)
            {
                _findNextText = Time.unscaledTime + 0.5f;
                if (line != _findStatusFull || _findStatus.text.Length == 0 && line.Length > 0)
                {
                    _findStatusFull = line;
                    _findStatus.text = Ellipsize(_findStatus, "", line, _findStatus.rectTransform.rect.width - 4f);
                }
            }
        }

        /// <summary>Speed level 0..8 (the dashes; two levels a sail segment); the server takes a fraction of full sail.</summary>
        void SailStep(int delta)
        {
            int level = Mathf.Clamp((_speedLevel < 0 ? 0 : _speedLevel) + delta, 0, 8);
            _speedLevel = level;
            _sailLevel = (level + 1) / 2;
            Client?.SetSailSpeed(level / 8f);
        }

        // The selected object's window (wn_3dwnd FUN_100f8f50 / FUN_100f9500), centred at the top: background draw.ini
        // Other_00000923 (part003 1,1-143,59: filigree and the portrait square) with the 54 x 54 photo in the square, the name
        // under it on a half-black box, and above it either the land bar (control.ini Other_00000249_Other_00000453HP: frame
        // part003 144,18-286,30, fill 145,9-284,16 at +2,+2; RatioHP; object kinds 1,2,3,8,10,13,123) or three sea bars side by
        // side, each frame 144,30-233,41, centred as a group: hull 237,56-323,63 (RatioShipHP), sail 237,68-323,75
        // (RatioSailHP), sailors 237,44-323,51 (RatioSailorHP). A shown bar sits at y 2 and pushes the window down to y 12.
        // Measured on the 0.70 arena captures (102-v070-live 53/56): bar 441..583 x 2..14, portrait square 487..539,
        // name box 496..527 x 68..83. The state icons (objstate/SelectObjState.ini position 55,27) start right of the square.
        RectTransform _targetWin;
        Image _targetPhoto, _targetHpFrame, _targetNameBack, _targetBoard;
        readonly Image[] _targetSeaFrames = new Image[3], _targetSeaFills = new Image[3];
        int _targetPhotoKey = -1;

        void BuildTarget()
        {
            const float W = 142;
            _targetBox = UiKit.Node(_w.transform, "target", 0, 0, W, 90);
            _targetBox.anchorMin = _targetBox.anchorMax = new Vector2(0.5f, 1f);
            _targetBox.pivot = new Vector2(0f, 1f);
            _targetBox.anchoredPosition = new Vector2(-71f, 0f); // x 441 on the 1024 reference, centred on wider screens
            _targetWin = UiKit.Node(_targetBox, "window", 0, 12, W, 58);
            var hole = UiKit.Node(_targetWin, "photoWindow", 50, 8, 44, 45);
            hole.gameObject.AddComponent<RectMask2D>();
            _targetPhoto = Pic(hole, "photo", -5, -4, 54, 54, null);
            var targetBack = Pic(_targetWin, "back", 0, 0, W, 58, P3(1, 1, 143, 59));
            // a click on the window of a selected player (or playerbot) opens his profile on the Interact Friend-making page:
            // nationality, rank, total skill level, profession and level (Soldier96 BOTS-01; the 0.70 window shows the name only)
            targetBack.raycastTarget = true;
            targetBack.gameObject.AddComponent<Button>().onClick.AddListener(() =>
            {
                var picked = Ui.TargetId != 0 ? Client?.World.Find(Ui.TargetId) : null;
                if (picked != null && picked.Category == EntityCategory.Player) Ui.Panel<FriendsPanel>().Inspect(picked.Name);
            });
            _targetNameBack = Pic(_targetWin, "nameBack", 0, 56, 10, 16, UiStyle.White);
            _targetNameBack.color = new Color(0, 0, 0, 0.78f); // 50 % black in the original's gamma-space blend
            _targetName = UiKit.Label(_targetWin, 0, 56, W, 16, "", 12, Color.white, TextAnchor.MiddleCenter, "name");
            UnityEngine.Object.Destroy(_targetName.GetComponent<Shadow>());
            // an open task wants this ship boarded, not sunk: the stunt Grappling's own picture beside her
            _targetBoard = Pic(_targetWin, "board", 104, 18, 24, 24, UiData.SkillIcon("US_HOOK"));
            _targetBoard.raycastTarget = true;
            UiTooltip.Attach(_targetBoard, () => Core.Loc.Tr("Your task needs this ship boarded, not sunk."));
            _targetBoard.gameObject.SetActive(false);
            _targetHpFrame = Pic(_targetBox, "hpFrame", 0, 2, W, 12, P3(144, 18, 286, 30));
            _targetHp = Pic(_targetHpFrame.transform, "fill", 2, 2, 139, 7, P3(145, 9, 284, 16));
            _targetHp.type = Image.Type.Filled; _targetHp.fillMethod = Image.FillMethod.Horizontal;
            Sprite[] fills = { P3(237, 56, 323, 63), P3(237, 68, 323, 75), P3(237, 44, 323, 51) };
            for (int i = 0; i < 3; i++)
            {
                _targetSeaFrames[i] = Pic(_targetBox, "seaBar" + i, (W - 3 * 89) / 2f + 89 * i, 2, 89, 11, P3(144, 30, 233, 41));
                _targetSeaFills[i] = Pic(_targetSeaFrames[i].transform, "fill", 2, 2, 86, 7, fills[i]);
                _targetSeaFills[i].type = Image.Type.Filled; _targetSeaFills[i].fillMethod = Image.FillMethod.Horizontal;
            }
            _targetBuffs = new BuffBar(_targetBox, "SelectObjState", 45, 0, "buffs");
            _targetBox.gameObject.SetActive(false);
        }

        static bool LandBarKind(Entity e)
        {
            var view = WorldController.Instance != null ? WorldController.Instance.ViewOf(e.Id) : null;
            return view != null ? !view.IsShip : e.Category != EntityCategory.Ship;
        }

        // ---- new mail envelope and team member frames (second audit sections 20 and 23) --------------------------------

        Image _mail;
        int _mailCount;
        bool _mailReceiving;
        RectTransform _team;
        sealed class PartyRow
        {
            public RectTransform Root;
            public Image Frame, Face, Hp, Resource;
            public Text Name, Detail;
            public int Id, Photo = -1;
        }
        readonly List<PartyRow> _teamRows = new List<PartyRow>();

        void BuildMailAndTeam()
        {
            // a closed envelope above the ship wheel when letters wait; click: "Start to receive?", then it opens
            var box = Place("mail", 852, 630, 30, 26, true, true);
            _mail = UiKit.Paint(box.gameObject, P3(297, 126, 320, 148) ?? UiStyle.White, Color.white, true);
            var b = box.gameObject.AddComponent<Button>();
            b.onClick.AddListener(MailClicked);
            UiTooltip.Attach(_mail, () => _mailReceiving ? "Click to read your messages" : "You have new message(s)");
            box.gameObject.SetActive(false);
            _team = Place("team", 930, 262, 94, 330, true);
            BuildCrew();
        }

        public void ShowMail(int count)
        {
            if (_mail == null) return;
            _mailCount = Math.Max(1, count);
            _mailReceiving = false;
            _mail.color = Color.white;
            _mail.transform.gameObject.SetActive(true);
        }

        void MailClicked()
        {
            if (!_mailReceiving)
            {
                Ui.Panel<MessageBoxPanel>().Ask("You have " + _mailCount + " message(s). Read them now? (Log off or change scenes meanwhile and they are lost.)", () =>
                {
                    _mailReceiving = true;
                    _mail.color = new Color(1f, 0.85f, 0.35f); // the open (yellow) envelope
                    Client?.FetchLetters();
                });
                return;
            }
            _mail.transform.gameObject.SetActive(false);
            Ui.Panel<MailPanel>().ReadFirst();
        }

        PartyRow MakePartyRow(int n)
        {
            var root = UiKit.Node(_team, "teammate" + n, 0, 80 * n, 92, 78);
            var row = new PartyRow { Root = root };
            row.Frame = Pic(root, "frame", 23, 0, 46, 46, P3(46, 4, 98, 58) ?? UiStyle.Frame);
            row.Face = Pic(root, "portrait", 28, 5, 36, 36, null);
            UiKit.Image(root, "bars", 1, 46, 90, 11, UiStyle.White, new Color(.07f, .05f, .03f, .9f));
            row.Hp = UiKit.Image(root, "health", 2, 47, 88, 5, UiStyle.White, new Color32(95, 205, 88, 255));
            row.Resource = UiKit.Image(root, "resource", 2, 53, 88, 3, UiStyle.White, new Color32(91, 174, 237, 255));
            foreach (var img in new[] { row.Hp, row.Resource })
            {
                img.type = Image.Type.Filled;
                img.fillMethod = Image.FillMethod.Horizontal;
            }
            row.Name = UiKit.Label(root, 0, 57, 92, 13, "", 11, Color.white, TextAnchor.MiddleCenter, "name");
            row.Detail = UiKit.Label(root, 0, 69, 92, 11, "", 10, Interact.Gold, TextAnchor.MiddleCenter, "healthText");
            foreach (var label in new[] { row.Name, row.Detail })
            {
                label.gameObject.AddComponent<Shadow>().effectDistance = new Vector2(1, -1);
                label.horizontalOverflow = HorizontalWrapMode.Overflow;
                label.verticalOverflow = VerticalWrapMode.Overflow;
            }
            Interact.Hit(UiKit.Node(root, "partyTarget" + n, 0, 0, 92, 78), () => Ui.PickTeammate(row.Id));
            _teamBuffs.Add(new BuffBar(root, "TeamObjState", 20, 0, "buffs" + n));
            return row;
        }

        void TickTeam(GameClient c)
        {
            var t = UiData.Table("Team");
            // Keep portraits usable while selecting a support skill or managing the team.
            if (t != null && t.Rows.Count > 1)
            {
                // left of the boarding deck's crew panel while it shows (teammates are not on the deck: their frames stay, "Away")
                var position = new Vector2(Ui.Panel<PartyPanel>().IsOpen || Ui.Panel<SkillPanel>().IsOpen ? -448 : _crewShown ? -94 - CrewW - 6 : -94, -262);
                if (_team.anchoredPosition != position) _team.anchoredPosition = position;
            }
            int n = 0;
            if (t != null && t.Rows.Count > 1)
                foreach (var row in t.Rows)
                {
                    string name = UiData.Cell(row, t, "Name");
                    if (name == c.World.Self.Name || n >= 4) continue;
                    if (n >= _teamRows.Count) _teamRows.Add(MakePartyRow(n));
                    var r = _teamRows[n];
                    r.Root.gameObject.SetActive(true);
                    r.Id = GameUi.TeamId(row, t);
                    int photo = UiData.CellInt(row, t, "Photo");
                    if (r.Photo != photo)
                    {
                        r.Photo = photo;
                        r.Face.sprite = VcoUi.Sprites.Icon(photo);
                    }
                    Ui.Party.TryGetValue(r.Id, out var mate);
                    bool here = mate != null && mate.Here;
                    r.Frame.color = Ui.TargetId == r.Id ? Color.yellow : Color.white;
                    r.Face.color = !r.Face.sprite ? Color.clear : here ? Color.white : Color.gray;
                    r.Name.text = name;
                    r.Name.color = Ui.TargetId == r.Id ? Color.yellow : here ? Color.white : Color.gray;
                    r.Hp.fillAmount = mate == null ? 0 : (float)mate.Health / Mathf.Max(1, mate.MaxHealth);
                    r.Resource.fillAmount = mate == null ? 0 : (float)mate.Resource / Mathf.Max(1, mate.MaxResource);
                    r.Detail.text = here ? mate.Role + " " + Mathf.RoundToInt(100 * r.Hp.fillAmount) + "%" : "Away";
                    _teamBuffs[n].Owner = here ? r.Id : 0;
                    _teamBuffs[n].Root.gameObject.SetActive(here);
                    if (here) _teamBuffs[n].Tick(c);
                    n++;
                }
            for (int i = n; i < _teamRows.Count; i++) _teamRows[i].Root.gameObject.SetActive(false);
        }

        // ---- boarding deck crew panel (owner request 2026-12-20) ------------------------------------------------------
        // On the boarding deck (map type 6) both crews stand as portraits on the right, under the status box and above the
        // buttons over the ship wheel (y 184..576 on the 1024 x 768 reference): "Your crew" (the player, then his deck
        // sailors) over "Enemy" (the captain, then his sailors), each row a compact copy of the team frame (the part003
        // portrait frame, the green HP and blue SP bars, the name and HP under it). Data: SeaEvent BoardingCrew
        // (BoardingCrew). A fallen unit stays in its place, greyed, with "Fallen". A click on an own portrait selects him
        // for a heal or buff (TeamTarget, as a team frame), a click on an enemy is a click on him on the deck (attack). The
        // team frames move left of the panel meanwhile, and the quest tracker gives way.
        const float CrewW = 120, CrewRowH = 30, CrewHeadH = 14, CrewTop = 184, CrewGap = 4;
        const int DeckMapType = 6;
        sealed class CrewRow
        {
            public RectTransform Root;
            public Image Frame, Face, Hp, Resource, Back;
            public Text Name, Detail;
            public int Id, Photo = -1;
            public string FullName = "";
        }
        RectTransform _crew;
        Text _crewOwnHead, _crewEnemyHead;
        readonly List<CrewRow> _crewRows = new List<CrewRow>();
        readonly Dictionary<int, string> _crewNames = new Dictionary<int, string>();
        int _crewScene = -1;
        bool _onDeck, _crewShown;

        void BuildCrew()
        {
            _crew = Place("boardingCrew", 1024 - CrewW - 2, CrewTop, CrewW, 2 * CrewHeadH + 12 * CrewRowH + CrewGap, true);
            _crewOwnHead = CrewHeader("ownCrew", "Your crew");
            _crewEnemyHead = CrewHeader("enemyCrew", "Enemy");
            _crew.gameObject.SetActive(false);
        }

        Text CrewHeader(string name, string caption)
        {
            var head = UiKit.Node(_crew, name, 0, 0, CrewW, CrewHeadH);
            var label = UiKit.Label(head, 0, -1, CrewW - 2, CrewHeadH, caption, 11, Interact.Gold, TextAnchor.MiddleRight, "caption");
            label.gameObject.AddComponent<Shadow>().effectDistance = new Vector2(1, -1);
            // the divider under each group's caption
            UiKit.Image(head, "line", 0, CrewHeadH - 2, CrewW, 1, UiStyle.White, new Color32(232, 191, 32, 170));
            return label;
        }

        CrewRow MakeCrewRow(int n)
        {
            var root = UiKit.Node(_crew, "crew" + n, 0, 0, CrewW, CrewRowH);
            var row = new CrewRow { Root = root };
            row.Back = UiKit.Image(root, "back", 0, 1, CrewW, CrewRowH - 2, UiStyle.White, new Color(0f, 0f, 0f, 0.35f));
            // the team frame's portrait (part003 46,4-98,58 around a 36 px face), scaled to the row: 28 px around 22 px
            float fx = CrewW - 29;
            row.Frame = Pic(root, "frame", fx, 1, 28, 28, P3(46, 4, 98, 58) ?? UiStyle.Frame);
            row.Face = Pic(root, "portrait", fx + 3, 4, 22, 22, null);
            float bw = fx - 4;
            UiKit.Image(root, "bars", 2, 12, bw, 9, UiStyle.White, new Color(.07f, .05f, .03f, .9f));
            row.Hp = UiKit.Image(root, "health", 3, 13, bw - 2, 4, UiStyle.White, new Color32(95, 205, 88, 255));
            row.Resource = UiKit.Image(root, "resource", 3, 18, bw - 2, 2, UiStyle.White, new Color32(91, 174, 237, 255));
            foreach (var img in new[] { row.Hp, row.Resource })
            {
                img.type = Image.Type.Filled;
                img.fillMethod = Image.FillMethod.Horizontal;
            }
            row.Name = UiKit.Label(root, 2, 0, bw, 12, "", 10, Color.white, TextAnchor.MiddleLeft, "name");
            row.Detail = UiKit.Label(root, 2, 20, bw, 10, "", 9, Interact.Gold, TextAnchor.MiddleLeft, "healthText");
            foreach (var label in new[] { row.Name, row.Detail })
            {
                label.gameObject.AddComponent<Shadow>().effectDistance = new Vector2(1, -1);
                label.horizontalOverflow = HorizontalWrapMode.Overflow;
                label.verticalOverflow = VerticalWrapMode.Overflow;
            }
            Interact.Hit(UiKit.Node(root, "crewTarget" + n, 0, 0, CrewW, CrewRowH), () => CrewClicked(row.Id));
            UiTooltip.Attach(row.Frame, () => row.FullName);
            return row;
        }

        /// <summary>A crew portrait was clicked: an own standing sailor (or the player himself) is selected for a heal or
        /// buff, an enemy is clicked as on the deck (selected and attacked); a fallen unit does nothing.</summary>
        void CrewClicked(int id)
        {
            var c = Client;
            var unit = BoardingCrew.Find(id);
            if (c == null || unit == null) return;
            if (unit.Down)
            {
                ShowPrompt((unit.Own ? "Your " : "The enemy's ") + (unit.Kind == BoardingCrew.KindSailor ? "sailor" : "captain") + " has fallen.");
                return;
            }
            if (unit.Own) Ui.PickDeckAlly(id, unit.Kind == BoardingCrew.KindPlayer);
            else
            {
                Ui.TargetId = id;
                if (WorldController.Instance != null) WorldController.Instance.StartAttack(id);
                else c.Interact(id);
            }
        }

        static string Fit(Text label, string text, float width)
        {
            label.text = text;
            if (label.preferredWidth <= width || text.Length < 4) return text;
            string cut = text;
            while (cut.Length > 3)
            {
                cut = cut.Substring(0, cut.Length - 1).TrimEnd();
                label.text = cut + "...";
                if (label.preferredWidth <= width) break;
            }
            return label.text;
        }

        string CrewName(GameClient c, BoardingCrew.Unit u)
        {
            if (u.Kind == BoardingCrew.KindPlayer && u.Own) return c.World.Self.Name;
            var e = c.World.Find(u.Id);
            if (e != null && !string.IsNullOrEmpty(e.Name)) _crewNames[u.Id] = e.Name;
            if (_crewNames.TryGetValue(u.Id, out var name)) return name;
            return u.Kind == BoardingCrew.KindCaptain ? "Enemy Captain" : "Deck Sailor";
        }

        void TickCrew(GameClient c)
        {
            if (c.World.SceneId != _crewScene)
            {
                _crewScene = c.World.SceneId;
                _onDeck = CommandFunctions.State == DeckMapType;
                if (!_onDeck) _crewNames.Clear();
            }
            bool show = _onDeck && BoardingCrew.Active;
            if (show != _crewShown)
            {
                _crewShown = show;
                _crew.gameObject.SetActive(show);
                // the quest tracker shares this corner: it gives way while the crews are shown
                Ui.Panel<QuestLogPanel>().GiveWay = show;
            }
            if (!show) return;
            var self = c.World.Self;
            float y = 0;
            int n = 0;
            for (int side = 0; side < 2; side++)
            {
                var head = (side == 0 ? _crewOwnHead : _crewEnemyHead).transform.parent as RectTransform;
                head.anchoredPosition = new Vector2(0, -y);
                y += CrewHeadH;
                foreach (var u in BoardingCrew.Units)
                {
                    if (u.Side != side || n >= 12) continue;
                    if (n >= _crewRows.Count) _crewRows.Add(MakeCrewRow(n));
                    var r = _crewRows[n++];
                    r.Root.gameObject.SetActive(true);
                    r.Root.anchoredPosition = new Vector2(0, -y);
                    y += CrewRowH;
                    r.Id = u.Id;
                    // the player's own bars live (his entity), the others as the server last sent them
                    bool me = u.Own && u.Kind == BoardingCrew.KindPlayer;
                    int hp = me && !u.Down ? self.Int("HP", u.Hp) : u.Hp, maxHp = me ? self.Int("MaxHP", u.MaxHp) : u.MaxHp;
                    int sp = me ? self.Int("SP", u.Sp) : u.Sp, maxSp = me ? self.Int("MaxSP", u.MaxSp) : u.MaxSp;
                    int photo = me ? self.Int("Photo", u.Photo) : u.Photo;
                    if (r.Photo != photo)
                    {
                        r.Photo = photo;
                        r.Face.sprite = photo > 0 ? VcoUi.Sprites.Icon(photo) : null;
                    }
                    bool down = u.Down || hp <= 0;
                    bool picked = Ui.TargetId == u.Id || (me && Ui.TargetId == self.Id);
                    string name = CrewName(c, u);
                    if (r.FullName != name)
                    {
                        r.FullName = name;
                        Fit(r.Name, name, CrewW - 33);
                    }
                    Color tone = down ? Color.gray : picked ? Color.yellow : u.Own ? Color.white : new Color(1f, .78f, .74f);
                    r.Frame.color = down ? Color.gray : picked ? Color.yellow : Color.white;
                    r.Face.color = !r.Face.sprite ? Color.clear : down ? new Color(.35f, .35f, .35f, 1f) : Color.white;
                    r.Name.color = tone;
                    r.Back.color = down ? new Color(0f, 0f, 0f, 0.2f) : u.Own ? new Color(0f, 0f, 0f, 0.35f) : new Color(0.25f, 0f, 0f, 0.35f);
                    r.Hp.fillAmount = down ? 0 : Ratio(hp, Mathf.Max(1, maxHp));
                    r.Resource.fillAmount = maxSp > 0 && !down ? Ratio(sp, maxSp) : 0;
                    r.Resource.gameObject.SetActive(maxSp > 0);
                    r.Detail.text = down ? "Fallen" : hp + "/" + maxHp;
                    r.Detail.color = down ? Color.gray : Interact.Gold;
                }
                if (side == 0) y += CrewGap;
            }
            for (int i = n; i < _crewRows.Count; i++) _crewRows[i].Root.gameObject.SetActive(false);
        }

        readonly World.TabTarget _tab = new World.TabTarget();

        /// <summary>TAB: the nearest one to attack, then the next. Players only with the option "Use Tab to lock a player?" (GAME FUNCTIONS);
        /// whoever is on the player's side, talks or is dead is left out.</summary>
        public void CycleTarget()
        {
            var c = Client;
            if (c == null) return;
            bool players = Flow.Config.TabPlayers, atSea = UiData.AtSea;
            var (x, z) = c.World.Self.PositionAt(GameClient.Now);
            var near = new List<(float Distance, int Id)>();
            foreach (var e in c.World.Entities.Values)
            {
                bool player = e.Kind == ObjectKind.Player || e.Kind == ObjectKind.SeaPlayer || e.Kind == ObjectKind.OceanPlayer;
                bool foe = atSea ? e.Category == EntityCategory.Ship : World.Foes.TabMayChoose(e);
                if (player ? !players : !foe) continue;
                if (e.Int("Dead") != 0 || e.Int("RatioHP", 100) <= 0 || e.Int("SelectState", 3) == WorldController.FriendlySelectState) continue;
                if (player && e.Int("TeamNum") != 0 && e.Int("TeamNum") == c.World.Self.Int("TeamNum")) continue;
                var (ex, ez) = e.PositionAt(GameClient.Now);
                float d = (ex - x) * (ex - x) + (ez - z) * (ez - z);
                if (atSea || d <= World.TabTarget.LandReach * World.TabTarget.LandReach) near.Add((d, e.Id));
            }
            near.Sort();
            int next = _tab.Next(near.ConvertAll(n => n.Id), Ui.TargetId, Time.unscaledTimeAsDouble);
            if (next != 0) WorldController.Choose(next);
            else ShowPrompt("Nobody to attack is near.");
        }

        static float Ratio(int value, int max) => max > 0 ? Mathf.Clamp01((float)value / max) : 0f;

        Button _leaveGroup;
        Sprite _leaveNormal, _leaveOver, _leaveGrey;
        int _leaveState, _leaveScene;

        /// <summary>Server script CanLeaveGroup: the Leave button's state for the scene it was sent in (a scene change hides it
        /// until the server sends it again).</summary>
        void SetLeaveGroup(int state)
        {
            _leaveState = state;
            _leaveScene = Client?.World.SceneId ?? 0;
            if (_leaveGroup == null) return;
            bool grey = state < 0;
            _leaveNormal = VcoUi.Sprites.Draw("Other_00000547") ?? _leaveNormal;   // in the language of now
            _leaveOver = VcoUi.Sprites.Draw("Other_00000548");
            _leaveGrey = VcoUi.Sprites.Draw("Other_00000549");
            _leaveGroup.image.sprite = grey && _leaveGrey != null ? _leaveGrey : _leaveNormal;
            if (!grey && _leaveOver != null)
            {
                _leaveGroup.transition = Selectable.Transition.SpriteSwap;
                _leaveGroup.spriteState = new SpriteState { highlightedSprite = _leaveOver, pressedSprite = _leaveOver };
            }
            else _leaveGroup.transition = Selectable.Transition.None;
            _leaveGroup.gameObject.SetActive(state != 0);
        }

        string LeaveGroupTip()
        {
            if (_leaveState == 2) return SuspendTips.Render("CanLeaveGroup2") ?? "Click to leave the collecting field.";
            string title = "<color=" + UiTooltip.Yellow + ">Leave</color>\n";
            // a land instance floor (rc10): the same button takes the player back out to the instance's portal
            if (!UiData.AtSea)
                return _leaveState < 0 ? title + "You cannot leave during combat."
                    : title + "Click to leave the instance: back outside at its entrance.";
            return _leaveState < 0 ? title + "You cannot leave yet: you are under attack."
                : title + "Click to sail out to the open sea.";
        }

        GameObject _teleportBack;

        public override void Tick()
        {
            var c = Client;
            if (c == null || _w == null) return;
            // the HUD stays under every window: a click on a HUD part raises it (VcoWindow.OnPointerDown) and a scene change
            // reopens it last, which put the OpenVCO "Find NPC" / "Scripts" buttons over the NPC menu, shop and bank
            if (_w.transform.GetSiblingIndex() != 0) _w.transform.SetAsFirstSibling();
            var self = c.World.Self;
            if (_teleportBack != null) _teleportBack.SetActive(self.Int("Dead") != 0);
            if (self.Int("Dead") == 0) GameWindows.ArrestOver(Ui);
            if (_leaveGroup != null)
                _leaveGroup.gameObject.SetActive(_leaveState != 0 && c.World.SceneId == _leaveScene && self.Int("Dead") == 0);
            TickFaces();
            TickMinimap(c);
            TickCrew(c);
            TickTeam(c);
            Ui.Panel<QuestLogPanel>().UpdateHud(_w.transform, c, _notices);
            Ui.Panel<WorldMapPanel>().Track();
            bool atSea = UiData.AtSea;
            _landStatus.gameObject.SetActive(!atSea);
            _seaStatus.gameObject.SetActive(atSea);
            _sailBar.gameObject.SetActive(atSea);
            // the ammunition / reload bar is the offshore battle HUD: the 0.70 client shows it in the port-scale sea scenes
            // (95-v070-final/20-sea-start) and not on the high-seas world map (93-v070-partB/20-worldmap-1000003, 80-audit3/
            // 183-ocean-sailing-62), where battles move offshore
            _ammoBar.gameObject.SetActive(atSea && self.Kind != ObjectKind.OceanSelf);
            LayoutUnderMap(atSea);
            TickFindNpc(c);
            TickAutopilot(atSea);
            int hp = self.Int("HP"), maxHp = self.Int("MaxHP"), sp = self.Int("SP"), maxSp = self.Int("MaxSP");
            _workExp = self.Int("WorkExp");
            _workExpMax = self.Int("WorkExpMax");
            if (_workFill != null) _workFill.fillAmount = _workExpMax > 0 ? Mathf.Clamp01((float)_workExp / _workExpMax) : 0f;
            // the 0.70 HUD groups thousands (5,000,000; audit 74.7)
            string money = self.Int("Money").ToString("#,0", CultureInfo.InvariantCulture);
            if (!atSea)
            {
                _hp.Set(hp, maxHp, hp + "/" + maxHp, true);
                _sp.Set(sp, maxSp, sp + "/" + maxSp, true);
                _money.Set(money);
                // the portrait number is the vocation level WorkLevel (0.70 wn_3dwnd), the total skill level before it arrives
                int level = self.Properties.ContainsKey("WorkLevel") ? self.Int("WorkLevel") : self.Int("Level");
                if (_levelText != null) _levelText.text = level.ToString(CultureInfo.InvariantCulture);
                int photo = self.Int("Photo");
                if (_face != null && photo != _facePhoto)
                {
                    _facePhoto = photo;
                    var fs = photo != 0 ? VcoUi.Sprites.Icon(photo) : null;
                    _face.sprite = fs;
                    _face.color = fs != null ? Color.white : new Color(0, 0, 0, 0);
                }
            }
            else
            {
                var shipItem = UiData.Item(ViewId.Ship, 1);
                int hull = self.Properties.ContainsKey("S/HP") ? self.Int("S/HP") : UiText.Int(shipItem, "S/HP");
                int hullMax = self.Properties.ContainsKey("S/MaxHP") ? self.Int("S/MaxHP") : UiText.Int(shipItem, "S/MaxHP");
                if (hullMax <= 0) { hullMax = 100; hull = self.Int("RatioShipHP", 100); }
                int sail = self.Properties.ContainsKey("S/SailHP") ? self.Int("S/SailHP") : UiText.Int(shipItem, "S/SailHP");
                int sailMax = self.Properties.ContainsKey("S/MaxSailHP") ? self.Int("S/MaxSailHP") : UiText.Int(shipItem, "S/MaxSailHP");
                if (sailMax <= 0) { sailMax = 100; sail = self.Int("RatioSailHP", 100); }
                int crew = self.Int("NumSailor", UiText.Int(shipItem, "NumSailor")), bad = self.Int("NumSailorBad", 0);
                int crewMax = Math.Max(1, self.Int("NumSailorMax", UiText.Int(shipItem, "NumSailorMax", crew)));
                _sHull.Set(hull, hullMax, hull + "/" + hullMax, false);
                _sSail.Set(sail, sailMax, sail + "/" + sailMax, false);
                _sCrew.Set(crew, crewMax, crew + "+" + bad + "/" + crewMax, false);
                _sSp.Set(sp, maxSp, sp + "/" + maxSp, false);
                int load = UiText.Int(shipItem, "S/Load"), loadMax = UiText.Int(shipItem, "S/LoadMax");
                _sCargo.Set(UiData.Items(ViewId.Ship).Count + "/" + load + "/" + loadMax);
                _sMoney.Set(money);
                int shipModel = ShipPictureModel(self, shipItem);
                if (shipModel != _shipPicModel)
                {
                    _shipPicModel = shipModel;
                    // interface/icon, not prop/ (prop/2001nn is a different small item picture)
                    var pic = shipModel > 0 ? VcoUi.Sprites.ShipPicture(shipModel % 1000) : null;
                    Debug.Log("[OpenVCO] HUD ship picture for model " + shipModel + ": " + (pic != null ? "icon " + (200100 + shipModel % 1000) : "item icon"));
                    if (pic == null && shipItem != null) pic = UiData.ItemIcon(shipItem);
                    _portrait.sprite = pic;
                    _portrait.color = pic != null ? Color.white : new Color(0, 0, 0, 0);
                }
                if (_shipLevelText != null) _shipLevelText.text = UiText.Int(shipItem, "S/Level", 0).ToString(CultureInfo.InvariantCulture);
                float wind = SceneEnvironment.SceneFloat(c.World.SceneProperties, "WindLevel", 1f);
                _windText.text = string.Format(OpenVCO.Core.Loc.Tr("Wind Power Level {0}"), Mathf.RoundToInt(wind));
                float speed = self.IsMoving(GameClient.Now) ? self.Speed : 0f;
                if (self.Kind == ObjectKind.OceanSelf) speed = WorldMapSpeed.ToDisplaySpeed(speed);
                _speedText.text = speed.ToString("0.0", CultureInfo.InvariantCulture);
                if (c.World.SceneId != _speedLevelScene) { _speedLevelScene = c.World.SceneId; _speedLevel = -1; _sailLevel = -1; }
                if (speed > 0.01f && _speedLevel < 0) { _speedLevel = 8; _sailLevel = 4; }
                int sails = speed > 0.01f ? Mathf.Max(1, _sailLevel) : 0;
                for (int i = 0; i < 4; i++) _sailSegs[i].sprite = i < sails ? _segOn : _segOff;
                int dashes = Mathf.Clamp(_speedLevel, 0, 8);
                _dashes.fillAmount = dashes == 0 ? 0f : (DashEnds[dashes - 1] + 1.5f) / 151f;
                float now = Time.unscaledTime;
                _reloadL.fillAmount = _reloadLEnd > now ? 1f - Mathf.Clamp01((_reloadLEnd - now) / Mathf.Max(0.01f, _reloadLEnd - _reloadLStart)) : 1f;
                _reloadR.fillAmount = _reloadREnd > now ? 1f - Mathf.Clamp01((_reloadREnd - now) / Mathf.Max(0.01f, _reloadREnd - _reloadRStart)) : 1f;
                TickAmmo(self);
            }
            // the 0.70 role class shows the provisions icon while SupplyDay (days of provisions left, server SupplySum /
            // SupplyCost) is below 3 (StateIcons summary); the properties "Provision" / "Victual" read before never arrive
            int supplyDays = self.Int("SupplyDay", -1);
            _provisions.gameObject.SetActive(UiData.AtSea && supplyDays >= 0 && supplyDays < 3);
            // target
            var target = Ui.TargetId != 0 ? c.World.Find(Ui.TargetId) : null;
            // the one the player talks to is named in the conversation window already
            _targetBox.gameObject.SetActive(target != null && !(TalkStage.On && TalkStage.Partner == Ui.TargetId));
            if (target != null)
            {
                // the name only (the original prints no level here)
                // an NPC by his personal name (docs/npc-names.md), his title stays for the Alt plate and the dialogue
                _targetName.text = target.Category == EntityCategory.Npc ? target.Shown : target.Name;
                _targetNameBack.rectTransform.sizeDelta = new Vector2(Mathf.Ceil(_targetName.preferredWidth) + 4, 16);
                _targetNameBack.rectTransform.anchoredPosition = new Vector2((142 - _targetNameBack.rectTransform.sizeDelta.x) / 2f, -56);
                _targetNameBack.enabled = target.Name.Length > 0;
                var p = target.Properties;
                bool land = LandBarKind(target);
                _targetBoard.gameObject.SetActive(!land && target.Category != EntityCategory.Player && Ui.Panel<QuestLogPanel>().WantsBoarded(target.Name));
                // gathering objects and other things without health show only their name
                bool hasHp = land
                    ? ItemModels.ItemModelIds.Kind(target.Int("Model")) != ItemModels.ItemModelKind.Prop && (p.ContainsKey("HP") || p.ContainsKey("RatioHP") || target.Category == EntityCategory.Monster || target.Category == EntityCategory.Player)
                    : true;
                if (land)
                {
                    int thp = target.Int("HP", -1), tmax = target.Int("MaxHP", -1);
                    _targetHp.fillAmount = thp >= 0 && tmax > 0 ? Ratio(thp, tmax) : Mathf.Clamp01(target.Int("RatioHP", 100) / 100f);
                }
                else
                {
                    _targetSeaFills[0].fillAmount = Mathf.Clamp01(target.Int("RatioShipHP", target.Int("RatioHP", 100)) / 100f);
                    _targetSeaFills[1].fillAmount = Mathf.Clamp01(target.Int("RatioSailHP", 100) / 100f);
                    _targetSeaFills[2].fillAmount = Mathf.Clamp01(target.Int("RatioSailorHP", 100) / 100f);
                }
                _targetHpFrame.gameObject.SetActive(land && hasHp);
                for (int i = 0; i < 3; i++) _targetSeaFrames[i].gameObject.SetActive(!land);
                _targetWin.anchoredPosition = new Vector2(0, hasHp ? -12 : 0);
                // the photo: a player's face (Photo), an NPC's portrait, a ship's interface/icon/2001nn picture; a player's ship at
                // sea shows its captain's face, an NPC ship its ship picture (Soldier96 UI-10, decision 2026-12-26)
                bool captain = !land && target.Category == EntityCategory.Player && target.Int("Photo", 0) > 0;
                int key = !land && !captain ? -2 - (EntityView.ModelOf(target) % 1000) : target.Int("Photo", target.Model);
                if (key != _targetPhotoKey)
                {
                    _targetPhotoKey = key;
                    Sprite pic = key >= 0 ? VcoUi.Sprites.Icon(key) : VcoUi.Sprites.ShipPicture(-2 - key);
                    _targetPhoto.sprite = pic;
                    _targetPhoto.color = pic != null ? Color.white : new Color(0, 0, 0, 0);
                    // a portrait has a free border of its own; an article's picture (a plant, a tree, an ore heap shows what it gives) has none
                    bool article = pic != null && pic.rect.width <= 40;
                    _targetPhoto.rectTransform.anchoredPosition = article ? new Vector2(2, -2) : new Vector2(-5, 4);
                    _targetPhoto.rectTransform.sizeDelta = article ? new Vector2(40, 40) : new Vector2(54, 54);
                }
                // no 0.70 picture of this creature: its own model's portrait, a few frames later
                if (land && _targetPhoto.sprite == null && target.Category != EntityCategory.Player && CreaturePortraits.Of(EntityView.ModelOf(target)) is Sprite drawn)
                {
                    _targetPhoto.sprite = drawn;
                    _targetPhoto.color = Color.white;
                }
            }
            // buffs: own row, the selected object's (0.70 asks with csBuffTable on every new selection), team mates'
            int targetId = target != null ? target.Id : 0;
            if (targetId != _buffAsked)
            {
                _buffAsked = targetId;
                if (targetId != 0 && c.Options.ClientVersion == ProtocolVersion.V070) c.RequestBuffTable(targetId);
            }
            _targetBuffs.Owner = targetId;
            _targetBuffs.Tick(c);
            _selfBuffs.Tick(c);
            BuffFx.Tick(c);
            _stateIcons?.Tick(c.World.Self, _provisions != null && _provisions.gameObject.activeSelf);
            ConditionFx.Tick(c);
            // calendar drums
            var props = c.World.SceneProperties;
            _drums[0].text = UiText.Int(props, "Month", 3).ToString("00");
            _drums[1].text = UiText.Int(props, "Day", 25).ToString("00");
            _drums[2].text = UiText.Int(props, "Hour", 0).ToString("00");
            if (!_chatHover) foreach (var e in _chatLines) if (e.Row != null && e.Row.activeSelf && Time.unscaledTime - e.Time >= 30f) e.Row.SetActive(false);
            TickCooldowns();
            TalkStage.Tick(Ui);
            Aside(_prompt, 190f);
            Aside(_alert, 160f);
            _explorationFeed.anchorMin = new Vector2(TalkStage.Middle, _explorationFeed.anchorMin.y);
            _explorationFeed.anchorMax = new Vector2(TalkStage.Middle, _explorationFeed.anchorMax.y);
            // news waits until the talk is over (the chat has it at once)
            if (TalkStage.On && Time.unscaledTime < _annUntil + Time.unscaledDeltaTime) _annUntil += Time.unscaledDeltaTime;
            if (_prompt != null) _prompt.enabled = Time.unscaledTime < _promptUntil;
            _notices?.Between(TalkStage.Left, TalkStage.Right);
            _notices?.Tick();
            TickExplorationPrompts();
            TickFlash();
            if (_annText != null) _annText.enabled = _annTitle.enabled = Time.unscaledTime < _annUntil && !TalkStage.On;
            if (_alert != null)
            {
                _alert.enabled = Time.unscaledTime < _alertUntil;
                if (_alert.enabled) { var ac = _alert.color; ac.a = 0.65f + 0.35f * Mathf.Abs(Mathf.Sin(Time.unscaledTime * 4f)); _alert.color = ac; }
            }
        }

        /// <summary>A centre line stands in the free part of the screen while the player talks to someone.
        /// The list of objectives at the right keeps its room; on a narrow screen, where nothing is left between the two, the line
        /// stands lower, under the people.</summary>
        void Aside(Text line, float y)
        {
            if (line == null) return;
            var rt = line.rectTransform;
            float right = TalkStage.Right, width = ((RectTransform)_w.transform).rect.width, clear = Mathf.Min(right, 1f - 225f / Mathf.Max(1f, width));
            if (TalkStage.On && (clear - TalkStage.Left) * width >= 260f) right = clear;
            else if (TalkStage.On) y = 560f;
            rt.anchoredPosition = new Vector2(rt.anchoredPosition.x, -y);
            if (Mathf.Approximately(rt.anchorMin.x, TalkStage.Left) && Mathf.Approximately(rt.anchorMax.x, right)) return;
            rt.anchorMin = new Vector2(TalkStage.Left, rt.anchorMin.y);
            rt.anchorMax = new Vector2(right, rt.anchorMax.y);
            line.horizontalOverflow = TalkStage.On ? HorizontalWrapMode.Wrap : HorizontalWrapMode.Overflow;
            line.verticalOverflow = VerticalWrapMode.Overflow;
        }

        /// <summary>Loads the next kind of cannon ball aboard (the magazine, view 9, by the server's kind index) on one side; says
        /// so when there is no other kind.</summary>
        void NextAmmo(bool left)
        {
            var self = Client?.World.Self;
            if (self == null) return;
            int current = self.Int(left ? "AmmoIndexL" : "AmmoIndexR", -1);
            var aboard = UiData.Items(9).Where(p => p.Value != null && UiText.Int(p.Value, "Amount", 0) > 0).Select(p => p.Key).OrderBy(k => k).ToList();
            int next = aboard.FirstOrDefault(k => k > current);
            if (next == 0) next = aboard.FirstOrDefault();
            if (next == 0 || next == current)
            {
                ShowPrompt(Core.Loc.Tr("You have no other kind of cannon ball aboard."), 4f);
                return;
            }
            Audio.VcoAudio.Click("SE3018");
            Client.Command("NextAmmo " + (left ? "L " : "R ") + next.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }

        void TickAmmo(Entity self)
        {
            bool IsAmmo(Dictionary<string, object> it)
            {
                if (it == null) return false;
                string n = UiText.ItemName(it);
                return n.IndexOf("Ball", StringComparison.OrdinalIgnoreCase) >= 0 || n.IndexOf("Shot", StringComparison.OrdinalIgnoreCase) >= 0
                    || n.IndexOf("Ammun", StringComparison.OrdinalIgnoreCase) >= 0;
            }
            Dictionary<string, object> Ammo(string prop)
            {
                int idx = self.Int(prop, -1);
                for (int view = 1; view <= 14; view++)
                {
                    if (idx >= 0 && IsAmmo(UiData.Item(view, idx))) return UiData.Item(view, idx);
                }
                for (int view = 1; view <= 14; view++)
                    foreach (var pair in UiData.Items(view)) if (IsAmmo(pair.Value)) return pair.Value;
                return null;
            }
            var l = Ammo("AmmoIndexL");
            var r = Ammo("AmmoIndexR");
            _ammoIconL.sprite = l != null ? UiData.ItemIcon(l) : null; _ammoIconL.color = l != null ? Color.white : new Color(0, 0, 0, 0);
            _ammoIconR.sprite = r != null ? UiData.ItemIcon(r) : null; _ammoIconR.color = r != null ? Color.white : new Color(0, 0, 0, 0);
            _ammoL.text = l != null ? UiText.Int(l, "Amount", 1).ToString() : "";
            _ammoR.text = r != null ? UiText.Int(r, "Amount", 1).ToString() : "";
        }
    }

    /// <summary>Reports pointer enter / exit (chat history hover).</summary>
    public sealed class HoverProbe : MonoBehaviour, UnityEngine.EventSystems.IPointerEnterHandler, UnityEngine.EventSystems.IPointerExitHandler
    {
        public Action<bool> Changed;
        public void OnPointerEnter(UnityEngine.EventSystems.PointerEventData e) => Changed?.Invoke(true);
        public void OnPointerExit(UnityEngine.EventSystems.PointerEventData e) => Changed?.Invoke(false);
    }
}

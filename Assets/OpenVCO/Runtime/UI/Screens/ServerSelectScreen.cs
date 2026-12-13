using OpenVCO.Core;
using OpenVCO.Protocol;
using UnityEngine;
using UnityEngine.UI;

namespace OpenVCO.UI
{
    /// <summary>
    /// "Choose a server". Beta 1.21: the Other_00000647 sea chart with the list server's game servers, Enter / Back.
    /// 0.70: the LoginInServerList.tga window (see <see cref="Enter070"/>), Enter / Exit below it; it is the first screen
    /// (before the account box, as the original) and lists the configured servers (GameFlow.ConfiguredServers).
    /// </summary>
    public sealed class ServerSelectScreen : UiScreen
    {
        VcoWindow _w, _chart;
        int _selected;
        RectTransform _list;
        float _lastClick;
        int _lastIndex = -1;
        bool _is070;
        RectTransform _frame;
        readonly System.Collections.Generic.List<Button> _serverButtons = new System.Collections.Generic.List<Button>();
        Image _check;
        Text _lastServer;

        /// <summary>The entries shown: 0.70 (server list first, before any login) the configured servers, the list
        /// server's entries otherwise.</summary>
        System.Collections.Generic.IReadOnlyList<ServerEntry> Servers => _first ? Flow.ConfiguredServers : Flow.Servers;
        bool _first;

        public override void Enter()
        {
            _first = Flow.ServerFirst;
            _w = UiKit.ScreenHolder("serverSelectScreen");
            // the chart over the 3D login scene (the ship sails on in the background)
            World.LoginStage.Show(World.LoginStage.Shot.Sea);
            var cfg = ClientConfig.Current;
            _is070 = cfg.Is070 && VcoUi.Sprites.Draw("bkLogin_ServerList") != null;
            if (_is070) { Enter070(cfg); return; }
            _chart = VcoUi.Open("Other_00000647");
            Transform holder = _w.transform;
            if (_chart != null)
            {
                _chart.Draggable = false;
                var crt = (RectTransform)_chart.transform;
                crt.SetParent(_w.transform, false);
                crt.anchorMin = crt.anchorMax = new Vector2(0.5f, 0.5f);
                crt.pivot = new Vector2(0.5f, 0.5f);
                crt.anchoredPosition = new Vector2(0, 0);
                holder = crt;
                _chart.SetVisible("ScrollBar", false);
            }
            _list = UiKit.ScrollList(holder, 70, 64, 452, 330, out _, "servers");
            UiKit.Label(holder, 70, 46, 300, 16, "Server", 12, UiStyle.Gold);
            UiKit.Label(holder, 330, 46, 190, 16, "Status", 12, UiStyle.Gold);
            UiKit.Button(holder, 160, 420, 90, 24, "Enter", Choose, "btnEnter");
            UiKit.Button(holder, 300, 420, 90, 24, "Back", () => { if (_first) Flow.Quit(); else Flow.BackToLogin(); }, "btnBack");
            Fill();
        }

        // ---- 0.70 ------------------------------------------------------------------------------------------------------

        /// <summary>
        /// 0.70 server list (capture audit/screenshots/91-v070-visual/01-front/01-server-select-hover.jpg, 1024x768; every
        /// position below was matched against it pixel by pixel). All art is control.ini / draw.ini's new server-list set on
        /// interface/LoginInServerList.tga: the frame bkLogin_ServerList (797x580: gold map frame, "Select a Server" ribbon,
        /// the painted "Recommended / New Servers" labels, the inner "Select a Server" panel with its two columns and the
        /// "Record the servers you log onto often." text) centred on the screen at 113,94; the server buttons btnServerSel
        /// (btnServer_Normal / _MouseIn, 159x28, MouseIn = selected) from frame 45,210 down the left column (the right column
        /// stays empty, as in the capture); the check box btnLastServer (965,31 empty / 988,31 ticked) at frame 131,531; the
        /// last-server field bkLastServer (206x25) at frame 333,531 ("Telecommunication > " + the remembered server, else the
        /// first one, in white); btnRefreshServer
        /// (142x39) at frame 548,521; Enter btnSelServer and Exit btnSelServer_Quit (207x54) below the frame at screen
        /// 320,694 / 516,694. The title art Other_00000538 (font.tga "Voyage Century / The March to Glory") sits at the
        /// screen's top-left corner, 9,0. control.ini's x/y of these sections (bkLogin_ServerList 80,225, bkLastServer
        /// 387,531) do not match the capture and are not used. [assumed]: the spacing of a second server button (32 px,
        /// second column after 9 rows; the capture has one server), the field click selecting the remembered server.
        /// The frame and buttons stay centred at any aspect (1024x768 ... 3440x1440, canvas matched on height); the title
        /// stays docked top-left like the original's fixed-pixel placement.
        /// </summary>
        void Enter070(ClientConfig cfg)
        {
            var sprites = VcoUi.Sprites;
            var holder = (RectTransform)_w.transform;
            // the title art, docked to the screen's top-left corner. OpenVCO: the "Voyage Century Online: Reborn" logo
            // (BrandLogo, 372x188: a little smaller than the 0.70 art's 451x232, so at 4:3 it ends above the frame's
            // painted "Recommended / New Servers" labels at y ~200) replaces the 0.70 art, which is then not built at
            // all; the 0.70 art only stands in when the logo texture is missing
            var logo = BrandLogo.Create(holder, "imgTitle", 12, 4, 188);
            var titleDraw = logo == null ? VcoUi.Library.Draws.Get("Other_00000538") : null;
            if (logo != null) _w.Add("imgTitle", logo.rectTransform);
            else if (titleDraw != null)
            {
                var title = UiKit.Image(holder, "imgTitle", 9, 0, titleDraw.Width, titleDraw.Height, sprites.Get(titleDraw));
                _w.Add("imgTitle", title.rectTransform);
            }
            // a 1024x768 composition centred on the screen
            var stage = UiKit.Node(holder, "stage", 0, 0, VcoUiBuilder.ReferenceWidth, VcoUiBuilder.ReferenceHeight);
            stage.anchorMin = stage.anchorMax = new Vector2(0.5f, 0.5f);
            stage.pivot = new Vector2(0.5f, 0.5f);
            stage.anchoredPosition = Vector2.zero;
            var frameDraw = VcoUi.Library.Draws.Get("bkLogin_ServerList");
            int fw = frameDraw?.Width ?? 797, fh = frameDraw?.Height ?? 580;
            var frame = UiKit.Image(stage, "bkLogin_ServerList", (VcoUiBuilder.ReferenceWidth - fw) / 2, (VcoUiBuilder.ReferenceHeight - fh) / 2, fw, fh, sprites.Get(frameDraw));
            _frame = frame.rectTransform;
            _w.Add("bkLogin_ServerList", _frame);

            // check box "Record the servers you log onto often."
            _check = UiKit.Image(_frame, "btnLastServer", 131, 531, 22, 23, sprites.Draw(cfg.RecordServer ? "btnLastServer_Select" : "btnLastServer_Normal"), null, true);
            var checkButton = _check.gameObject.AddComponent<Button>();
            checkButton.transition = Selectable.Transition.None;
            checkButton.onClick.AddListener(() =>
            {
                Audio.VcoAudio.Click("SE3001");
                cfg.RecordServer = !cfg.RecordServer;
                cfg.Save();
                Refresh070();
            });
            _w.Add("btnLastServer", _check.rectTransform);

            // the remembered server ("Telecommunication > NA_HH" in the capture: Login_set.INI [LastServer])
            var field = UiKit.Image(_frame, "bkLastServer", 333, 531, 206, 25, sprites.Draw("bkLastServer"), null, true);
            var fieldButton = field.gameObject.AddComponent<Button>();
            fieldButton.transition = Selectable.Transition.None;
            fieldButton.onClick.AddListener(SelectLastServer);
            _lastServer = UiKit.Label(field.rectTransform, 7, 0, 196, 25, "", 11, Color.white, TextAnchor.MiddleLeft, "text");
            _w.Add("bkLastServer", field.rectTransform);

            SpriteButton(_frame, "btnRefreshServer", 548, 521, "btnRefreshServer", () => { if (_first) Fill070(); else Flow.Login(); });
            SpriteButton(stage, "btnEnter", 320, 694, "btnSelServer", Choose);
            SpriteButton(stage, "btnExit", 516, 694, "btnSelServer_Quit", () => Flow.Quit());

            // the title art is drawn over the frame ("The March to Glory" overlaps its top-left corner, audit 102)
            _w.Find("imgTitle")?.SetAsLastSibling();
            string last = cfg.RecordServer ? cfg.LastServer : null;
            for (int i = 0; i < Servers.Count; i++)
                if (!string.IsNullOrEmpty(last) && Servers[i].Name == last) _selected = i;
            Fill070();
        }

        /// <summary>A button on the server-list art: draw primitives NAME_Normal / _MouseIn / _MouseDown.</summary>
        Button SpriteButton(Transform parent, string name, float x, float y, string draw, System.Action onClick)
        {
            var sprites = VcoUi.Sprites;
            var d = VcoUi.Library.Draws.Get(draw + "_Normal");
            var img = UiKit.Image(parent, name, x, y, d?.Width ?? 100, d?.Height ?? 30, sprites.Get(d), null, true);
            var b = img.gameObject.AddComponent<Button>();
            b.targetGraphic = img;
            b.transition = Selectable.Transition.SpriteSwap;
            var over = sprites.Draw(draw + "_MouseIn");
            b.spriteState = new SpriteState { highlightedSprite = over, pressedSprite = sprites.Draw(draw + "_MouseDown") ?? over, selectedSprite = img.sprite };
            var nav = b.navigation;
            nav.mode = Navigation.Mode.None;
            b.navigation = nav;
            b.onClick.AddListener(() => Audio.VcoAudio.Click("SE3001"));
            b.onClick.AddListener(() => onClick());
            _w.Add(name, img.rectTransform);
            return b;
        }

        void Fill070()
        {
            foreach (var b in _serverButtons) if (b != null) Object.Destroy(b.gameObject);
            _serverButtons.Clear();
            var sprites = VcoUi.Sprites;
            var normal = sprites.Draw("btnServer_Normal");
            var over = sprites.Draw("btnServer_MouseIn");
            var servers = Servers;
            for (int i = 0; i < servers.Count; i++)
            {
                int index = i;
                float x = 45 + (i / 9) * 175, y = 210 + (i % 9) * 32;
                var img = UiKit.Image(_frame, "btnServer" + i, x, y, 159, 28, i == _selected ? over : normal, null, true);
                var b = img.gameObject.AddComponent<Button>();
                b.targetGraphic = img;
                b.transition = Selectable.Transition.SpriteSwap;
                b.spriteState = new SpriteState { highlightedSprite = over, pressedSprite = over, selectedSprite = img.sprite };
                var nav = b.navigation;
                nav.mode = Navigation.Mode.None;
                b.navigation = nav;
                b.onClick.AddListener(() => Audio.VcoAudio.Click("SE3001"));
                b.onClick.AddListener(() => Click(index));
                UiKit.Label(img.rectTransform, 0, 0, 159, 28, servers[i].Name, 11, Color.white, TextAnchor.MiddleCenter, "text");
                _w.Add("btnServer" + i, img.rectTransform);
                _serverButtons.Add(b);
            }
            Refresh070();
        }

        void Refresh070()
        {
            var cfg = ClientConfig.Current;
            if (_check != null) _check.sprite = VcoUi.Sprites.Draw(cfg.RecordServer ? "btnLastServer_Select" : "btnLastServer_Normal");
            // "Telecommunication > NA_HH" in the original (Login_set.INI [LastServer]: line group > server); the remembered
            // server, else the first listed one (live 0.70: "Telecommunication > Localhost" after a login)
            string last = !string.IsNullOrEmpty(cfg.LastServer) ? cfg.LastServer : Servers.Count > 0 ? Servers[0].Name : "";
            if (_lastServer != null) _lastServer.text = cfg.RecordServer && last.Length > 0 ? "Telecommunication > " + last : "";
        }

        void SelectLastServer()
        {
            var cfg = ClientConfig.Current;
            if (!cfg.RecordServer || string.IsNullOrEmpty(cfg.LastServer)) return;
            for (int i = 0; i < Servers.Count; i++)
                if (Servers[i].Name == cfg.LastServer) { Click(i); return; }
        }

        // ---- shared ----------------------------------------------------------------------------------------------------

        void Fill()
        {
            if (_is070) { Fill070(); return; }
            UiKit.Clear(_list);
            var servers = Servers;
            for (int i = 0; i < servers.Count; i++)
            {
                int index = i;
                ServerEntry s = servers[i];
                string mark = i == _selected ? "<color=#ffd66e>> </color>" : "   ";
                var row = UiKit.Row(_list, $"{mark}<b>{s.Name}</b>   <color=#b2ad8a>{s.Address}:{s.Port}</color>", () => Click(index), UiStyle.Text, 13, 24);
                var status = UiKit.Label(row.transform.parent, 260, 4, 120, 16, "<color=#7fe07f>Online</color>", 13, UiStyle.Text, TextAnchor.UpperLeft, "status");
                status.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
            }
        }

        void Click(int index)
        {
            bool dbl = index == _lastIndex && Time.unscaledTime - _lastClick < 0.4f;
            _lastIndex = index;
            _lastClick = Time.unscaledTime;
            _selected = index;
            Fill();
            if (dbl) Choose();
        }

        void Choose()
        {
            if (Servers.Count == 0) return;
            int index = Mathf.Clamp(_selected, 0, Servers.Count - 1);
            var cfg = ClientConfig.Current;
            if (_is070 && cfg.RecordServer && cfg.LastServer != Servers[index].Name)
            {
                cfg.LastServer = Servers[index].Name;
                cfg.Save();
            }
            // 0.70: Enter opens the account box; the login then enters this server (GameFlow.Login maps it onto the list)
            if (_first) Flow.ChooseConfiguredServer(index);
            else Flow.ChooseServer(index);
        }

        public override void Tick()
        {
            var kb = UnityEngine.InputSystem.Keyboard.current;
            if (kb != null && kb.enterKey.wasPressedThisFrame && !Ui.Panel<MessageBoxPanel>().IsOpen) Choose();
        }

        public override void Exit()
        {
            VcoUi.Close("Other_00000647");
            VcoUi.Close("serverSelectScreen");
            _serverButtons.Clear();
        }
    }
}

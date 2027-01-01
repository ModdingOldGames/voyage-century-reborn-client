using System;
using System.Collections.Generic;
using OpenVCO.Client;
using OpenVCO.Core;
using OpenVCO.Game;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace OpenVCO.UI
{
    /// <summary>
    /// The original Control Panel (Ctrl+Q, the wheel's system button): DlgSystem.xml at (675,115) with the gold caps menu
    /// RELOG / SET DISPLAY / SET SOUND / SET CHAT / GAME FUNCTIONS / STAFF / VERSION INFO / OPERATION / EXIT. Each page
    /// replaces the menu, has a "Yes" button and the back arrow at the top-right. Values live in openvco.json
    /// (ClientConfig) with the shipped system_set.ini defaults; OPERATION drives the mouse mapping, GAME FUNCTIONS the name
    /// plates, SET CHAT the chat filters, SET SOUND the listener volume.
    /// </summary>
    public sealed class ControlPanel : UiPanel
    {
        public override bool RightSlot => true;
        public enum Page { Main, Display, Sound, Chat, Game, Staff, Version, Operation }
        static readonly string[] Pages = { "wnd_main", "wnd_displayset", "wnd_soundset", "wnd_chatset", "wnd_gamefun", "wnd_gameOur", "wnd_gameVersion", "wnd_operating" };
        VcoWindow _w;
        Page _page;
        readonly List<Action> _load = new List<Action>(), _save = new List<Action>();

        protected override VcoWindow Build()
        {
            _w = OpenXml("dlgSystem");
            if (_w == null) return UiKit.Panel("dlgSystem", "Control Panel", 349, 511, 675, 115);
            // (675, 115) is the right-hand column at 1024 x 768 (1.21 capture 12-system/control-panel.png): kept against the
            // right edge at wider screens like the other column windows
            var dock = (RectTransform)_w.transform;
            dock.anchorMin = dock.anchorMax = new Vector2(1, 1);
            dock.pivot = new Vector2(0, 1);
            dock.anchoredPosition = new Vector2(675 - VcoUiBuilder.ReferenceWidth, -115);
            var root = _w.transform;
            Click(root, "wnd_main/btn_option0", () => { Hide(); Client?.AskLogout(); });
            Click(root, "wnd_main/btn_option1", () => ShowPage(Page.Display));
            Click(root, "wnd_main/btn_option2", () => ShowPage(Page.Sound));
            Click(root, "wnd_main/btn_option3", () => ShowPage(Page.Chat));
            Click(root, "wnd_main/btn_option4", () => ShowPage(Page.Game));
            Click(root, "wnd_main/btn_option5", () => ShowPage(Page.Staff));
            Click(root, "wnd_main/btn_option6", () => ShowPage(Page.Version));
            Click(root, "wnd_main/btn_option7", () => ShowPage(Page.Operation));
            Click(root, "wnd_main/btn_option8", () => { Hide(); Ui.Panel<ExitPanel>().Show(); });
            Click(root, "wnd_main/btnOk", Hide);
            foreach (var p in Pages)
                if (p != "wnd_main") Click(root, p + "/btnOk", () => { Apply(); ShowPage(Page.Main); });
            // the X closes the window on every page (the window's own close button); the arrow, which its definition puts on the
            // same spot, stands left of it and leads from a page back to the menu
            Click(root, "btnReturn", () => ShowPage(Page.Main));
            if (root.Find("btnReturn") is RectTransform arrow) arrow.anchoredPosition -= new Vector2(25f, 0f);
            FitLabels(root);
            BuildDisplay(root);
            BuildSound(root);
            BuildChat(root);
            BuildGame(root);
            BuildOperation(root);
            FitGamePage(root);
            Text(root, "wnd_gameOur/mlistOur",
                "<color=#f0d060><Voyage Century> Production Name list</color>\n\nSuzhou Snail Electronic Company\n\n" +
                "<color=#f0d060>" + Core.Branding.ProductTitle + "</color>\nUnity remake of the 2007 client,\nplaying from your own install");
            Text(root, "wnd_gameVersion/mlistVersion",
                "\n\n\n\nAbout <color=#f0d060>Massive Multiplayer 3D Online Game <Voyage Century> v1.0</color>\n\n" +
                "Short Name <Voyage Century>\n\nClient-side Version <color=#f0d060>The Expedition of Lord 0.21</color>\n\n" +
                "Copyright(C) 2004 SnailGame Entertainment Co.,Ltd.\n\n" + Core.Branding.ProductTitle + " <color=#f0d060>" + Core.BuildInfo.Version + "</color>" +
                (Core.BuildInfo.Commits.Length > 0 ? "\n" + Core.BuildInfo.Commits : "") +
                (Audio.PeopleVoices.Authors.Length > 0 ? "\n\n" + Loc.Tr("Voices of the townsfolk (OpenGameArt.org, CC0):") + "\n" + Audio.PeopleVoices.Authors : "") +
                (Audio.PeopleVoices.Generated ? "\n\n" + Loc.Tr("Phrases of the townsfolk: voices made by AI (VoxCPM2)") : ""));
            return _w;
        }

        protected override void OnShow() => ShowPage(Page.Main);

        /// <summary>Labels wider than their box end in ".." (the original truncates and pops the full text on hover);
        /// placeholder magenta captions get the window text colour.</summary>
        static void FitLabels(Transform root)
        {
            foreach (var t in root.GetComponentsInChildren<UnityEngine.UI.Text>(true))
            {
                var c = t.color;
                if (c.r > 0.9f && c.g < 0.2f && c.b > 0.9f) t.color = UiStyle.Text;
                var box = t.transform.parent as RectTransform;
                if (box == null || box.GetComponent<Button>() != null || string.IsNullOrEmpty(t.text)) continue;
                float w = box.rect.width;
                if (w <= 4 || t.preferredWidth <= w) continue;
                string full = t.text, s = full;
                while (s.Length > 1)
                {
                    s = s.Substring(0, s.Length - 1);
                    t.text = s + "..";
                    if (t.preferredWidth <= w) break;
                }
                UiTooltip.Attach(t.transform.parent.GetComponent<Graphic>() ?? (Component)box, full);
            }
        }

        public void ShowPage(Page page)
        {
            if (!IsOpen) Show();
            _page = page;
            if (_w == null) return;
            for (int i = 0; i < Pages.Length; i++)
            {
                var t = _w.transform.Find(Pages[i]);
                if (t != null) t.gameObject.SetActive(i == (int)page);
            }
            foreach (var n in new[] { "btnReturn", "btnCloseWindow" }) _w.transform.Find(n)?.SetAsLastSibling();
            _w.transform.Find("btnReturn")?.gameObject.SetActive(page != Page.Main);
            Lengthen(page == Page.Game ? _gameExtra : page == Page.Display ? DisplayExtra : 0f);
            foreach (var l in _load) l();
        }

        // ---- the longer GAME FUNCTIONS page ------------------------------------------------------------------------

        const float DisplayExtra = 81f;
        float _gameExtra;
        readonly Dictionary<RectTransform, float> _baseHeights = new Dictionary<RectTransform, float>();

        /// <summary>The OpenVCO rows (Auto Navigate, Find NPC, Drag and drop items, Auto loot) run past the 0.70 sheet:
        /// its "Yes" button sits at 486 over the Find NPC row and the last two rows hang below the frame over the scene.
        /// The page's Yes button moves under the last row and, while GAME FUNCTIONS is open, the window grows by as much;
        /// the sheet art (part7 Other_00000251_Other_00000269) is drawn 9-sliced so only its plain navy body stretches
        /// (top rod / title band and bottom band unchanged). SET DISPLAY uses the same frame extension for the resolution controls.</summary>
        void FitGamePage(Transform root)
        {
            var page = root.Find("wnd_gamefun") as RectTransform;
            var ok = page != null ? page.Find("btnOk") as RectTransform : null;
            if (ok == null) return;
            float bottom = 0f;
            foreach (Transform t in page)
                if (t is RectTransform rt && t != ok && (t.name.StartsWith("cbx", StringComparison.Ordinal) || t.name.StartsWith("note", StringComparison.Ordinal)))
                    bottom = Mathf.Max(bottom, -rt.anchoredPosition.y + rt.sizeDelta.y);
            // the gap between a row and the Yes button: about one row pitch less the box (the original 0.70 rows are 30 apart)
            _gameExtra = Mathf.Max(0f, bottom + 21f - (-ok.anchoredPosition.y));
            ok.anchoredPosition -= new Vector2(0f, _gameExtra);
            var display = root.Find("wnd_displayset") as RectTransform;
            if (display?.Find("btnOk") is RectTransform displayOk)
                displayOk.anchoredPosition -= new Vector2(0f, DisplayExtra);
            Sprite sliced = null;
            void Remember(RectTransform rt)
            {
                if (rt == null || _baseHeights.ContainsKey(rt)) return;
                _baseHeights[rt] = rt.sizeDelta.y;
                var img = rt.GetComponent<Image>();
                if (img == null || img.sprite == null || img.type != Image.Type.Simple || img.sprite == UiStyle.White) return;
                var s = img.sprite;
                if (s.rect.height < 200f) return;
                // rod + title band (top 64 px) and the bottom band (44 px) stay; the navy body between them stretches
                if (sliced == null || sliced.texture != s.texture || sliced.rect != s.rect)
                    sliced = Sprite.Create(s.texture, s.rect, new Vector2(0.5f, 0.5f), s.pixelsPerUnit, 0, SpriteMeshType.FullRect, new Vector4(0f, 44f, 0f, 64f));
                img.sprite = sliced;
                img.type = Image.Type.Sliced;
                img.fillCenter = true;
            }
            Remember((RectTransform)root);
            Remember(root.Find("body-fill") as RectTransform);
            Remember(page);
            Remember(display);
        }

        void Lengthen(float extra)
        {
            foreach (var kv in _baseHeights)
                if (kv.Key != null) kv.Key.sizeDelta = new Vector2(kv.Key.sizeDelta.x, kv.Value + extra);
            KeepOnScreen();
        }

        float _lifted;

        /// <summary>The lengthened GAME FUNCTIONS page (OpenVCO rows under the 0.70 ones) ran past the bottom of the screen with
        /// its Yes button: the window moves up as far as needed (not above the top edge) while a long page is open and goes
        /// back to its place for the others.</summary>
        void KeepOnScreen()
        {
            var dock = _w != null ? _w.transform as RectTransform : null;
            var parent = dock != null ? dock.parent as RectTransform : null;
            if (parent == null) return;
            float top = -dock.anchoredPosition.y + _lifted; // where the window sits when not lifted
            float room = parent.rect.height - dock.sizeDelta.y - 4f;
            float wanted = Mathf.Max(0f, Mathf.Min(top, room));
            _lifted = top - wanted;
            dock.anchoredPosition = new Vector2(dock.anchoredPosition.x, -wanted);
        }

        void Apply()
        {
            foreach (var s in _save) s();
            var cfg = ClientConfig.Current;
            cfg.Save();
            Audio.VcoAudio.Ensure().ApplyVolumes();
            World.DisplayOptions.Apply();
            Game.WorldController.Instance?.ApplyCameraOptions();
        }

        // ---- control helpers ----------------------------------------------------------------------------------------

        static void Click(Transform root, string path, Action a)
        {
            var t = root.Find(path);
            var b = t != null ? t.GetComponent<Button>() : null;
            if (b == null) return;
            b.onClick.AddListener(() => a());
        }

        static void Text(Transform root, string path, string text)
        {
            var t = root.Find(path);
            if (t == null) return;
            var label = t.GetComponentInChildren<UnityEngine.UI.Text>(true);
            if (label == null) label = UiKit.Label(t, 6, 6, ((RectTransform)t).rect.width - 12, 380, "", 12, UiStyle.Text, TextAnchor.UpperCenter, "text", true);
            label.alignment = TextAnchor.UpperCenter;
            label.horizontalOverflow = HorizontalWrapMode.Wrap;
            label.supportRichText = true;
            label.text = text;
        }

        /// <summary>Check button: the original face is replaced by a small gold-ticked box.</summary>
        void Check(Transform root, string path, Func<bool> get, Action<bool> set)
        {
            var t = root.Find(path);
            if (t == null) return;
            // CheckButton/Default: Other_00000254_Other_00000272_Other_00000234 (empty box, part7 0,0,15,14) and the gold
            // tick _273 (16,0,31,14) as its mousein / mousedown art: a checked box shows the pressed art
            bool value = false;
            void Show() => Interact.Select(t, value);
            _load.Add(() => { value = get(); Show(); });
            _save.Add(() => set(value));
            var b = t.GetComponent<Button>();
            if (b != null)
            {
                b.transition = Selectable.Transition.None;
                b.onClick.AddListener(() => { value = !value; Show(); });
            }
        }

        /// <summary>Radio group: buttons share one value.</summary>
        void Radio(Transform root, string[] paths, Func<int> get, Action<int> set, Action<int> onPick = null)
        {
            // RadioButton/SmallRound: Other_00000400 (empty ring) / Other_00000401 (set) as default / mousedown art
            var dots = new List<Transform>();
            int value = 0;
            void Show() { for (int i = 0; i < dots.Count; i++) Interact.Select(dots[i], i == value); }
            for (int i = 0; i < paths.Length; i++)
            {
                int index = i;
                var t = root.Find(paths[i]);
                dots.Add(t);
                if (t == null) continue;
                var b = t.GetComponent<Button>();
                if (b == null) continue;
                b.transition = Selectable.Transition.None;
                b.onClick.AddListener(() => { value = index; Show(); onPick?.Invoke(index); });
            }
            _load.Add(() => { value = get(); Show(); });
            _save.Add(() => set(value));
        }

        /// <summary>Yes/No combo box: clicking cycles the value.</summary>
        void YesNo(Transform root, string path, Func<bool> get, Action<bool> set)
        {
            var t = root.Find(path);
            if (t == null) return;
            var rt = (RectTransform)t;
            rt.sizeDelta = new Vector2(67, 20);
            var face = t.Find("wnd_combobox");
            var list = t.Find("listbox");
            if (list != null) list.gameObject.SetActive(false);
            foreach (var old in t.GetComponentsInChildren<UnityEngine.UI.Text>(true)) old.text = "";
            var hit = UiKit.Image(t, "hit", 0, 0, 67, 20, UiStyle.White, new Color(0, 0, 0, 0), true);
            var label = UiKit.Label(hit.transform, 6, 3, 44, 14, "", 12, Color.white, TextAnchor.UpperLeft, "value");
            var b = hit.gameObject.AddComponent<Button>();
            bool value = false;
            _load.Add(() => { value = get(); label.text = value ? "Yes" : "No"; });
            _save.Add(() => set(value));
            b.onClick.AddListener(() => { value = !value; label.text = value ? "Yes" : "No"; });
        }

        /// <summary>Scroll bar used as a slider (0..max).</summary>
        void Slider(Transform root, string path, int max, Func<int> get, Action<int> set)
        {
            var t = root.Find(path);
            if (t == null) return;
            var rt = (RectTransform)t;
            foreach (var n in new[] { "btn_sub", "btn_add" }) { var c = t.Find(n); if (c != null) c.gameObject.SetActive(false); }
            var thumb = t.Find("btn_track") as RectTransform;
            if (thumb == null) return;
            var s = t.gameObject.AddComponent<SliderDrag>();
            s.Thumb = thumb;
            s.Max = max;
            thumb.anchorMin = thumb.anchorMax = new Vector2(0, 0.5f);
            thumb.pivot = new Vector2(0.5f, 0.5f);
            var img = t.GetComponent<Image>();
            if (img != null) img.raycastTarget = true;
            _load.Add(() => s.Set(get()));
            _save.Add(() => set(s.Value));
        }

        sealed class SliderDrag : MonoBehaviour, IPointerDownHandler, IDragHandler
        {
            public RectTransform Thumb;
            public int Max = 100;
            public int Value;
            /// <summary>Told after every move: true = by the player's hand.</summary>
            public Action<bool> Changed;
            public void Set(int v, bool byHand = false)
            {
                Value = Mathf.Clamp(v, 0, Max);
                float w = ((RectTransform)transform).rect.width;
                Thumb.anchoredPosition = new Vector2(Value / (float)Mathf.Max(1, Max) * w, 0);
                Changed?.Invoke(byHand);
            }
            void Pick(PointerEventData e)
            {
                var rt = (RectTransform)transform;
                if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(rt, e.position, e.pressEventCamera, out var local)) return;
                float k = Mathf.Clamp01((local.x + rt.rect.width * rt.pivot.x) / Mathf.Max(1f, rt.rect.width));
                Set(Mathf.RoundToInt(k * Max), true);
            }
            public void OnPointerDown(PointerEventData e) => Pick(e);
            public void OnDrag(PointerEventData e) => Pick(e);
        }

        // ---- pages --------------------------------------------------------------------------------------------------

        void DisplayRows(Transform page)
        {
            if (page == null) return;
            List<Vector2Int> sizes = null;
            Vector2Int size = default;
            bool windowed = false, changed = false;
            Text Row(string name, string caption, float y, Action<int> step)
            {
                UiKit.Label(page, 24, y, 135, 20, caption, 12, UiStyle.Gold, TextAnchor.MiddleLeft);
                UiKit.IconButton(page, 164, y, 20, 20, VcoUi.Sprites.Draw("Other_00000243") ?? UiStyle.ArrowRight, () => step(-1), "prev" + name);
                UiKit.IconButton(page, 307, y, 20, 20, VcoUi.Sprites.Draw("Other_00000246") ?? UiStyle.ArrowLeft, () => step(1), "next" + name);
                return UiKit.Label(page, 184, y, 123, 20, "", 12, UiStyle.Text, TextAnchor.MiddleCenter, "lbl" + name);
            }
            var limits = ResolutionGuard.FpsLimits;
            int limitIndex = 0;
            Text resolution = null, mode = null, fps = null;
            // the city weather (CityWeatherFx): how much is drawn, and whether lightning may brighten the screen
            string[] weatherNames = { "Off", "Simple", "Detailed" };
            int weather = 2;
            bool flashes = true;
            Text weatherText = null, flashText = null;
            resolution = Row("Resolution", "Resolution", 470, Step);
            mode = Row("ScreenMode", "Display mode", 494, _ => { windowed = !windowed; changed = true; Refresh(); });
            fps = Row("FpsLimit", "FPS limit", 518, delta =>
            {
                limitIndex = (limitIndex + delta + limits.Length) % limits.Length;
                Refresh();
            });
            weatherText = Row("WeatherEffects", "Weather effects", 542, delta => { weather = (weather + delta + 3) % 3; Refresh(); });
            flashText = Row("LightningFlashes", "Lightning flashes", 566, _ => { flashes = !flashes; Refresh(); });
            void Refresh()
            {
                weatherText.text = weatherNames[weather];
                flashText.text = flashes ? "Yes" : "No";
                resolution.text = size.x + " x " + size.y;
                mode.text = windowed ? "Windowed" : "Fullscreen";
                fps.text = limits[limitIndex] == 0 ? "Unlimited" : limits[limitIndex] + " FPS";
            }
            void Step(int delta)
            {
                if (sizes.Count == 0) return;
                int index = sizes.IndexOf(size);
                size = sizes[index < 0 ? 0 : (index + delta + sizes.Count) % sizes.Count];
                changed = true;
                Refresh();
            }
            _load.Add(() =>
            {
                if (_page != Page.Display) return;
                limitIndex = Math.Max(0, Array.IndexOf(limits, ClientConfig.Current.FpsLimit));
                sizes = ResolutionGuard.Sizes();
                size = new Vector2Int(Screen.width, Screen.height);
                windowed = !Screen.fullScreen;
                changed = false;
                weather = Mathf.Clamp(ClientConfig.Current.WeatherEffects, 0, 2);
                flashes = ClientConfig.Current.LightningFlashes;
                Refresh();
            });
            _save.Add(() =>
            {
                if (_page != Page.Display) return;
                var c = ClientConfig.Current;
                c.WeatherEffects = weather;
                c.LightningFlashes = flashes;
                if (c.FpsLimit != limits[limitIndex])
                {
                    c.FpsLimit = limits[limitIndex];
                    ResolutionGuard.ApplyFpsLimit(c.FpsLimit);
                }
                if (!changed) return;
                c.ScreenWidth = size.x;
                c.ScreenHeight = size.y;
                c.Windowed = windowed;
                ResolutionGuard.SetSize(size, windowed);
            });
        }

        void BuildDisplay(Transform r)
        {
            var c = ClientConfig.Current;
            Slider(r, "wnd_displayset/sbLight", 1000, () => c.Brightness, v => c.Brightness = v);
            Click(r, "wnd_displayset/btnDefault", () => { c.Brightness = 475; foreach (var l in _load) l(); });
            Check(r, "wnd_displayset/cbUseStatusEffect", () => c.FxPlayer, v => c.FxPlayer = v);
            Check(r, "wnd_displayset/cbDynamicLight", () => c.DynamicLight, v => c.DynamicLight = v);
            Check(r, "wnd_displayset/cbSceneShadnow", () => c.SceneShadow, v => c.SceneShadow = v);
            Check(r, "wnd_displayset/cbWaterShadnow", () => c.WaterReflection, v => c.WaterReflection = v);
            Check(r, "wnd_displayset/cbBump", () => c.WaterBubbles, v => c.WaterBubbles = v);
            Check(r, "wnd_displayset/cbShipTrail", () => c.WaterRipple, v => c.WaterRipple = v);
            Slider(r, "wnd_displayset/sbPaticles", 100, () => c.FxParticles, v => c.FxParticles = v);
            Slider(r, "wnd_displayset/sbSpecialEffectCount", 100, () => c.FxOthers, v => c.FxOthers = v);
            Slider(r, "wnd_displayset/sbShipShadnow", 100, () => c.ReflectionAmount, v => c.ReflectionAmount = v);
            Slider(r, "wnd_displayset/sbRoleShdnow", 100, () => c.RoleShadow, v => c.RoleShadow = v);
            Slider(r, "wnd_displayset/sbMaxVisibleSceneObjectCount", 100, () => c.ModelDistance, v => c.ModelDistance = v);
            WaterQualityRow(r);
            HdTexturesRow(r);
            DisplayRows(r.Find("wnd_displayset"));
            // "the number of detailed ships" and "Effects of textures": every ship and texture is drawn in full
            Drop(r.Find("wnd_displayset"), 303f, 320f);
            Drop(r.Find("wnd_displayset"), 160f, 182f);
            string[] modes = { "display_highspeed", "display_normal", "display_highpicture", "display_custom" };
            Radio(r, new[] { "wnd_displayset/rbtn_highspeed", "wnd_displayset/rbtn_normal", "wnd_displayset/rbtn_highdisplay", "wnd_displayset/rbtn_custom" },
                () => Math.Max(0, Array.IndexOf(modes, c.DisplayType)), v => c.DisplayType = modes[v], v => Preset(modes[v]));
        }

        /// <summary>OpenVCO extension on the water block of SET DISPLAY (right of its heading): "Water: Original / Enhanced /
        /// Enhanced High", a click cycles; saved with Yes (openvco.json WaterQuality).</summary>
        void WaterQualityRow(Transform r)
        {
            var page = r.Find("wnd_displayset");
            if (page == null) return;
            var c = ClientConfig.Current;
            int value = c.WaterQuality;
            var label = UiKit.Label(page, 196, 233, 150, 16, "", 12, new Color32(240, 200, 40, 255), TextAnchor.MiddleLeft, "lblWaterQuality");
            label.raycastTarget = true;
            void Show() => label.text = Core.Loc.Tr("Water: ") + Core.Loc.Tr(World.WaterQuality.Names[Mathf.Clamp(value, 0, 2)]);
            var b = label.gameObject.AddComponent<Button>();
            b.transition = Selectable.Transition.None;
            b.onClick.AddListener(() => { value = (value + 1) % 3; Show(); });
            _load.Add(() => { value = c.WaterQuality; Show(); });
            _save.Add(() => World.WaterQuality.Set(value));
        }

        /// <summary>OpenVCO option under the water label of SET DISPLAY: "HD textures: Yes / No", a click toggles; saved with
        /// Yes (openvco.json HdTextures) and applied live: VcoAssets.ReloadTextures swaps every loaded texture between the
        /// upscaled overrides (ClientConfig.HdTexturePath) and the originals; textures without an override stay original.</summary>
        void HdTexturesRow(Transform r)
        {
            var page = r.Find("wnd_displayset");
            if (page == null) return;
            var c = ClientConfig.Current;
            bool value = c.HdTextures;
            bool generator = HdGeneratorPanel.Available;
            if (generator) UiKit.Button(page, 256, 248, 86, 21, "Generate HD", () => Ui.Panel<HdGeneratorPanel>().Show(), "btnGenerateHD");
            var label = UiKit.Label(page, 196, 251, generator ? 59 : 150, 16, "", 12, new Color32(240, 200, 40, 255), TextAnchor.MiddleLeft, "lblHdTextures");
            label.raycastTarget = true;
            void Show() => label.text = (generator ? "HD: " : Core.Loc.Tr("HD textures: ")) + Core.Loc.Tr(value ? "Yes" : "No");
            var b = label.gameObject.AddComponent<Button>();
            b.transition = Selectable.Transition.None;
            b.onClick.AddListener(() => { value = !value; Show(); });
            _load.Add(() => { value = c.HdTextures; Show(); });
            _save.Add(() =>
            {
                if (c.HdTextures == value) return;
                c.HdTextures = value;
                Rendering.VcoAssets.Instance.ReloadTextures();
            });
            UiTooltip.Attach(label, "<color=" + UiTooltip.Yellow + ">HD textures</color>\nUpscaled textures from " + c.HdTexturePath + " where they exist, else the originals.\nSwitches at once.");
        }

        /// <summary>system_set.ini [display_*] presets (High speed / Normal / High Quality).</summary>
        void Preset(string section)
        {
            var c = ClientConfig.Current;
            Formats.Ini.IniSection s = null;
            try
            {
                string path = System.IO.Path.Combine(c.ClientPath, "system_set.ini");
                if (System.IO.File.Exists(path)) s = Formats.Ini.IniFile.Load(path).GetSection(section);
            }
            catch (Exception) { }
            bool On(string k, bool d) => s != null ? (s.GetInt(k) ?? (d ? 1 : 0)) != 0 : d;
            switch (section)
            {
                case "display_highspeed": c.DynamicLight = On("DynamicLight", false); c.SceneShadow = On("SceneShadow", false); c.WaterReflection = On("WaterShadow", false); c.WaterRipple = On("ShipTrail", false); c.WaterBubbles = On("Bump", false); c.FxPlayer = On("UseStatusEffect", false); c.FxParticles = 0; c.RoleShadow = 0; c.ModelDistance = 25; c.WeatherEffects = 1; break;
                case "display_normal": c.DynamicLight = On("DynamicLight", true); c.SceneShadow = On("SceneShadow", true); c.WaterReflection = On("WaterShadow", true); c.WaterRipple = On("ShipTrail", true); c.WaterBubbles = On("Bump", false); c.FxPlayer = On("UseStatusEffect", true); c.FxParticles = 100; c.RoleShadow = 25; c.ModelDistance = 50; c.WeatherEffects = 2; break;
                case "display_highpicture": c.DynamicLight = true; c.SceneShadow = true; c.WaterReflection = true; c.WaterRipple = true; c.WaterBubbles = true; c.FxPlayer = true; c.FxParticles = 100; c.RoleShadow = 100; c.ModelDistance = 100; c.WeatherEffects = 2; break;
                default: return;
            }
            c.DisplayType = section;
            foreach (var l in _load) l();
        }

        void BuildSound(Transform r)
        {
            var c = ClientConfig.Current;
            VoicesRow(r.Find("wnd_soundset"), c);
            Slider(r, "wnd_soundset/sbSound", 100, () => c.SoundVolume, v => c.SoundVolume = v);
            Slider(r, "wnd_soundset/sbMusic", 100, () => c.MusicVolume, v => c.MusicVolume = v);
        }

        /// <summary>"Voices" (OpenVCO): a third row like the two of 0.70, a copy of the music row one pitch (29) lower with its own caption;
        /// under it the volume as a number, "Off" at the left end.</summary>
        void VoicesRow(Transform page, ClientConfig c)
        {
            if (page == null || !(page.Find("sbMusic") is RectTransform music)) return;
            const float pitch = 29f;
            float top = music.anchoredPosition.y;
            var row = new List<RectTransform>();
            foreach (Transform t in page)
                if (t is RectTransform rt && Mathf.Abs(rt.anchoredPosition.y - top) < 3f) row.Add(rt);
            foreach (var from in row)
            {
                var copy = (RectTransform)UnityEngine.Object.Instantiate(from.gameObject, page, false).transform;
                copy.name = from == music ? "sbVoices" : from.name + "Voices";
                copy.anchoredPosition = from.anchoredPosition - new Vector2(0f, pitch);
                if (from != music && copy.GetComponentInChildren<Text>(true) is Text caption) caption.text = "Voices";
            }
            var value = UiKit.Label(page, 143, -top + pitch + 20f, 150, 16, "", 12, UiStyle.Text, TextAnchor.MiddleCenter, "lblVoices");
            bool touched = false;
            Slider(page, "sbVoices", 100, () => { touched = false; return c.VoicePercent; }, v => { if (touched || c.VoiceVolume >= 0) c.VoiceVolume = v; });
            var drag = page.Find("sbVoices").GetComponent<SliderDrag>();
            if (drag == null) return;
            drag.Changed = byHand => { touched |= byHand; value.text = drag.Value == 0 ? "Off" : drag.Value + " %"; };
        }

        /// <summary>Takes rows without anything behind them out of a page of 0.70 (their boxes stood there as empty rectangles) and moves what
        /// is below them up.</summary>
        static void Drop(Transform page, float from, float to)
        {
            if (page == null) return;
            foreach (Transform t in page)
            {
                if (!(t is RectTransform rt) || t.name == "btnOk") continue;
                float y = -rt.anchoredPosition.y;
                if (y >= to) rt.anchoredPosition += new Vector2(0f, to - from);
                else if (y >= from) t.gameObject.SetActive(false);
            }
        }

        static readonly string[] ChatKinds = { "Normal", "Private", "Public", "Team", "Cities", "Guild" };

        /// <summary>"Adjust Chat Info color": the box chooses the kind of line, the tick its own colour, R / G / B the colour.</summary>
        void ChatColours(Transform page, ClientConfig c)
        {
            var box = page.Find("cbxSelectChat") as RectTransform;
            var tick = page.Find("btnCheck");
            if (box == null || tick == null) return;
            box.sizeDelta = new Vector2(67, 20);
            box.Find("listbox")?.gameObject.SetActive(false);
            foreach (var old in box.GetComponentsInChildren<Text>(true)) old.text = "";
            var hit = UiKit.Image(box, "hit", 0, 0, 67, 20, UiStyle.White, new Color(0, 0, 0, 0), true);
            var caption = UiKit.Label(hit.transform, 5, 3, 46, 14, "", 12, Color.white, TextAnchor.UpperLeft, "value");
            var sliders = new SliderDrag[3];
            string[] names = { "sbColorRed", "sbColorGreen", "sbColorBlue" };
            int kind = 0;
            var chosen = new int[ChatKinds.Length]; // 0xRRGGBB, -1 = the game's own colour
            var filling = false;
            void Show()
            {
                filling = true;
                Color32 now = chosen[kind] < 0 ? HudScreen.GameChatColor(kind) : HudScreen.ColorOf(chosen[kind]);
                caption.text = ChatKinds[kind];
                caption.color = now;
                Interact.Select(tick, chosen[kind] >= 0);
                int[] parts = { now.r, now.g, now.b };
                for (int i = 0; i < 3; i++) sliders[i]?.Set(parts[i]);
                filling = false;
            }
            for (int i = 0; i < 3; i++)
            {
                Slider(page, names[i], 255, () => 0, _ => { });
                sliders[i] = page.Find(names[i])?.GetComponent<SliderDrag>();
                if (sliders[i] == null) return;
                sliders[i].Changed = byHand =>
                {
                    if (filling || !byHand) return;
                    chosen[kind] = sliders[0].Value << 16 | sliders[1].Value << 8 | sliders[2].Value; // moving a slider is choosing
                    Show();
                };
            }
            hit.gameObject.AddComponent<Button>().onClick.AddListener(() => { kind = (kind + 1) % ChatKinds.Length; Show(); });
            if (tick.GetComponent<Button>() is { } b)
            {
                b.transition = Selectable.Transition.None;
                b.onClick.AddListener(() =>
                {
                    Color32 own = HudScreen.GameChatColor(kind);
                    chosen[kind] = chosen[kind] >= 0 ? -1 : own.r << 16 | own.g << 8 | own.b;
                    Show();
                });
            }
            _load.Add(() => { for (int i = 0; i < chosen.Length; i++) chosen[i] = c.ChatColorOf(i); Show(); });
            _save.Add(() => c.ChatColors = (int[])chosen.Clone());
        }

        /// <summary>"Hide list": the players on the blacklist, five at a time; a click chooses one for "Cancel Shield".</summary>
        void ShieldList(Transform page)
        {
            var list = page.Find("mlistPlayer");
            if (list == null) return;
            const int shown = 5;
            var names = new List<string>();
            var rows = new Text[shown];
            string picked = null;
            int top = 0;
            void Show()
            {
                names.Clear();
                if (UiData.Table("Blacklist") is { } t) foreach (var row in t.Rows) names.Add(UiData.Cell(row, t, "Name"));
                top = Mathf.Clamp(top, 0, Mathf.Max(0, names.Count - shown));
                for (int i = 0; i < shown; i++)
                {
                    string name = top + i < names.Count ? names[top + i] : "";
                    rows[i].text = name;
                    rows[i].color = name.Length > 0 && name == picked ? (Color)UiStyle.Gold : UiStyle.Text;
                }
                list.Find("scrollbar")?.gameObject.SetActive(names.Count > shown);
            }
            for (int i = 0; i < shown; i++)
            {
                int row = i;
                var hit = UiKit.Image(list, "row" + i, 4, 2 + i * 15, 230, 15, UiStyle.White, new Color(0, 0, 0, 0), true);
                rows[i] = UiKit.Label(hit.transform, 2, 0, 226, 15, "", 12, UiStyle.Text, TextAnchor.MiddleLeft, "name");
                hit.gameObject.AddComponent<Button>().onClick.AddListener(() => { if (top + row < names.Count) picked = names[top + row]; Show(); });
            }
            Click(list, "scrollbar/btn_sub", () => { top--; Show(); });
            Click(list, "scrollbar/btn_add", () => { top++; Show(); });
            Click(page, "btnDelPlayer", () => { if (picked != null) Client?.RemoveFriend(picked, true); picked = null; });
            Click(page, "btnClearPlayer", () => { foreach (var n in names) Client?.RemoveFriend(n, true); picked = null; });
            Ui.Table += t => { if (t.Name == "Blacklist" && IsOpen) Show(); };
            _load.Add(Show);
        }

        void BuildChat(Transform r)
        {
            var c = ClientConfig.Current;
            var page = r.Find("wnd_chatset");
            if (page == null) return;
            // popular, Fleet and Merchant Alliance information: this game sends no such lines
            Drop(page, 172f, 238f);
            ChatColours(page, c);
            ShieldList(page);
            YesNo(r, "wnd_chatset/cbxNormalChat", () => c.ChatNormal, v => c.ChatNormal = v);
            YesNo(r, "wnd_chatset/cbxPrivateChat", () => c.ChatPrivate, v => c.ChatPrivate = v);
            YesNo(r, "wnd_chatset/cbxPubicChat", () => c.ChatPublic, v => c.ChatPublic = v);
            // [chat] team stands among the kinds of chat: the lines of the party. 0.70's English calls it a party request, which has its own row in Game Functions
            if (CaptionAt(page, 133f) is { } team) team.text = "Whether to receive party chat";
            YesNo(r, "wnd_chatset/cbxTeam", () => c.ChatTeam, v => c.ChatTeam = v);
            YesNo(r, "wnd_chatset/cbxFight", () => c.ChatFight, v => c.ChatFight = v);
            Slider(r, "wnd_chatset/sbChatBkColor", 100, () => c.ChatBackground, v => c.ChatBackground = v);
        }

        void BuildGame(Transform r)
        {
            var c = ClientConfig.Current;
            // "Hide names" (guild, fleet, profession: no plate shows them), then "sorting overlapped models"
            Drop(r.Find("wnd_gamefun"), 308f, 368f);
            Drop(r.Find("wnd_gamefun"), 248f, 278f);
            AutoNavigateRow(r);
            FindNpcRow(r);
            DragItemsRow(r);
            AutoLootRow(r);
            FiringArcsRow(r);
            MarketPriceRow(r);
            SeaSpoilsRow(r);
            CheatsRow(r);
            LanguageRow(r);
            YesNo(r, "wnd_gamefun/cbxTeamAsk", () => c.AllowTeam, v => c.AllowTeam = v);
            YesNo(r, "wnd_gamefun/cbxBuyAsk", () => c.AllowTrade, v => c.AllowTrade = v);
            YesNo(r, "wnd_gamefun/cboxLookName", () => c.ShowPlayerNames, v => c.ShowPlayerNames = v);
            YesNo(r, "wnd_gamefun/cbxShowMapBack", () => c.SmallMapBack, v => c.SmallMapBack = v);
            YesNo(r, "wnd_gamefun/cbxShowMapName", () => c.BigMapNames, v => c.BigMapNames = v);
            CounterAttackRow(r);
            YesNo(r, "wnd_gamefun/cbxPromptMessage", () => c.InformationWindow, v => c.InformationWindow = v);
            YesNo(r, "wnd_gamefun/cbxTabPlayer", () => c.TabPlayers, v => c.TabPlayers = v);
            // 0.70: "OldAction" Yes = the old action set; models spawned after the change use the chosen set
            YesNo(r, "wnd_gamefun/cbxOldAction", () => !Rendering.VcoAssets.Instance.Locator.NewActions, v =>
            {
                c.OldAction = v ? 1 : 0;
                var loc = Rendering.VcoAssets.Instance.Locator;
                if (loc.HasNewActionSet) loc.NewActions = !v;
            });
        }

        /// <summary>The caption of 0.70's row at this height of a page.</summary>
        static Text CaptionAt(Transform page, float y)
        {
            foreach (Transform t in page)
                if (t is RectTransform rt && Mathf.Abs(-rt.anchoredPosition.y - y) < 1f && rt.anchoredPosition.x < 30f && t.GetComponentInChildren<Text>(true) is { } text) return text;
            return null;
        }

        /// <summary>The automatic counter-attack (0.70's "Switch Retort", which has no box in its window) in the box of "the names of the goods in the
        /// exchange": our markets always name their goods. One setting with Passive Attack of the Autopilot window, kept per character.</summary>
        void CounterAttackRow(Transform r)
        {
            var page = r.Find("wnd_gamefun");
            if (page == null || page.Find("cbxShowBaleName") == null || !(CaptionAt(page, 224f) is { } caption)) return;
            caption.text = "Automatic counter-attack";
            caption.raycastTarget = true;
            UiTooltip.Attach(caption, "<color=" + UiTooltip.Yellow + ">Automatic counter-attack</color>\nOn land, when a monster attacks you while you stand idle, you strike back.\nNot while you walk, gather, craft, trade or talk.");
            YesNo(r, "wnd_gamefun/cbxShowBaleName", () => Game.Captain.Instance?.Profile?.PassiveAttack ?? false, v =>
            {
                if (Game.Captain.Instance?.Profile is not { } profile || profile.PassiveAttack == v) return;
                profile.PassiveAttack = v;
                Game.Captain.Instance.Touch();
            });
        }

        /// <summary>OpenVCO option on GAME FUNCTIONS under the last original row: "Auto Navigate (Ctrl+N)  Yes / No" on a copy of
        /// the original combo box (openvco.json AutoNavigate, default Yes). No hides the Scripts menu row and ends a voyage
        /// (Game/AutoNavigator.cs). Built before the original rows are wired, so the copy is the untouched XML control.</summary>
        void AutoNavigateRow(Transform r)
        {
            var page = r.Find("wnd_gamefun");
            if (page == null) return;
            var c = ClientConfig.Current;
            // below the OldAction row and its "(Reset the client ...)" note, or the last combo box when the install has none
            var anchor = page.Find("cbxOldAction") as RectTransform;
            float below = 46f;
            if (anchor == null) { anchor = page.Find("cbxShowBaleName") as RectTransform; below = 30f; }
            if (anchor == null) return;
            var copy = (RectTransform)UnityEngine.Object.Instantiate(anchor.gameObject, page).transform;
            copy.name = "cbxAutoNavigate";
            copy.anchoredPosition = anchor.anchoredPosition - new Vector2(0f, below);
            float y = -copy.anchoredPosition.y;
            var caption = UiKit.Label(page, 20, y + 2, 170, 16, "Auto Navigate (Ctrl+N)", 12, Color.white, TextAnchor.MiddleLeft, "lblAutoNavigate");
            caption.raycastTarget = false;
            YesNo(r, "wnd_gamefun/cbxAutoNavigate", () => c.AutoNavigate, v => c.AutoNavigate = v);
            UiTooltip.Attach(copy, "<color=" + UiTooltip.Yellow + ">Auto Navigate</color>\nOn the high seas the Scripts menu sails your ship to a chosen port and docks there.\nIt stops at once on pirates, a hit or your own orders.");
        }

        /// <summary>OpenVCO option on GAME FUNCTIONS under "Auto Navigate": "Find NPC (Ctrl+J)  Yes / No" on another copy of
        /// the original combo box (openvco.json FindNpc, default Yes). No hides the land button and ends a walk
        /// (Game/NpcFinderController.cs).</summary>
        void FindNpcRow(Transform r)
        {
            var page = r.Find("wnd_gamefun");
            if (page == null) return;
            var c = ClientConfig.Current;
            var anchor = page.Find("cbxAutoNavigate") as RectTransform;
            if (anchor == null) return;
            var copy = (RectTransform)UnityEngine.Object.Instantiate(anchor.gameObject, page).transform;
            copy.name = "cbxFindNpc";
            var wired = copy.Find("hit");
            if (wired != null) UnityEngine.Object.DestroyImmediate(wired.gameObject);
            copy.anchoredPosition = anchor.anchoredPosition - new Vector2(0f, 30f);
            float y = -copy.anchoredPosition.y;
            var caption = UiKit.Label(page, 20, y + 2, 170, 16, "Find NPC (Ctrl+J)", 12, Color.white, TextAnchor.MiddleLeft, "lblFindNpc");
            caption.raycastTarget = false;
            YesNo(r, "wnd_gamefun/cbxFindNpc", () => c.FindNpc, v => c.FindNpc = v);
            UiTooltip.Attach(copy, "<color=" + UiTooltip.Yellow + ">Find NPC</color>\nOn land a button walks you to anyone in the city, its port, suburbs and houses\nand opens the dialogue. It stops at once when you are attacked or move yourself.");
        }

        /// <summary>OpenVCO camera options on OPERATION under the mouse rows (openvco.json): "Camera collision" (default Yes:
        /// the camera stops at the walls of every land scene, towns included; No = the 0.70 camera, collision in caves,
        /// interiors and the wild only), "Fade objects in the way" (Yes), "Free camera" (Yes: wider pitch and zoom; No = the
        /// 0.70 limits) and "Camera follows behind" (No). Copies of a GAME FUNCTIONS Yes/No box; applied on OK.</summary>
        void CameraRows(Transform r)
        {
            var page = r.Find("wnd_operating");
            var source = r.Find("wnd_gamefun/cbxShowBaleName") ?? r.Find("wnd_gamefun/cbxDragItems");
            if (page == null || source == null) return;
            var c = ClientConfig.Current;
            var head = UiKit.Label(page, 20, 172, 200, 16, "Camera (OpenVCO)", 12, new Color32(201, 183, 95, 255), TextAnchor.MiddleLeft, "lblCameraHead");
            head.raycastTarget = false;
            void Row(string name, string caption, float y, Func<bool> get, Action<bool> set, string tip)
            {
                var copy = (RectTransform)UnityEngine.Object.Instantiate(source.gameObject, page).transform;
                copy.name = name;
                for (int i = copy.childCount - 1; i >= 0; i--)
                    if (copy.GetChild(i).name == "hit") UnityEngine.Object.DestroyImmediate(copy.GetChild(i).gameObject);
                copy.anchoredPosition = new Vector2(253f, -y);
                var label = UiKit.Label(page, 20, y + 2, 220, 16, caption, 12, new Color32(178, 173, 138, 255), TextAnchor.MiddleLeft, "lbl" + name.Substring(3));
                label.raycastTarget = false;
                YesNo(r, "wnd_operating/" + name, get, set);
                UiTooltip.Attach(copy, "<color=" + UiTooltip.Yellow + ">" + caption + "</color>\n" + tip);
            }
            Row("cbxCamCollision", "Camera collision", 194, () => c.CameraCollision, v => c.CameraCollision = v,
                "The camera stops in front of walls and houses in every town, port and land scene\ninstead of looking from inside them. No: as the original (caves and interiors only).");
            Row("cbxCamFade", "Fade objects in the way", 222, () => c.CameraFade, v => c.CameraFade = v,
                "Posts, lamps, trees and people between the camera and you are dithered away.");
            Row("cbxFreeCamera", "Free camera", 250, () => c.FreeCamera, v => c.FreeCamera = v,
                "Look up from just below the horizon to straight down, zoom from over the shoulder to far away\n(Shift + wheel tilts). On the world map the usual view stays until you tilt it; Home brings it back.\nNo: the original camera limits.");
            Row("cbxCamFollow", "Camera follows behind", 278, () => c.CameraFollowBehind, v => c.CameraFollowBehind = v,
                "While you walk or sail, the view turns behind you.");
            var talk = UiKit.Label(page, 20, 312, 200, 16, "Conversations (OpenVCO)", 12, new Color32(201, 183, 95, 255), TextAnchor.MiddleLeft, "lblTalkHead");
            talk.raycastTarget = false;
            Row("cbxTalkClassic", "Classic talk and shop windows", 334, () => c.ConversationWindow == 1, v =>
            {
                if (v == (c.ConversationWindow == 1)) return;
                c.ConversationWindow = v ? 1 : 0;
                Ui.Panel<NpcDialogPanel>().Switch();
            }, "Yes: talk to people in the small window of the original game.\nNo: the large window with pictures, keys and links. Switches at once.");
            Row("cbxTalkLarge", "Large letters in conversations", 362, () => c.ConversationTextSize > 0, v =>
            {
                if (v == (c.ConversationTextSize > 0)) return;
                c.ConversationTextSize = v ? 1 : 0;
                if (Ui.Panel<NpcDialogPanel>().IsOpen) Ui.Panel<NpcDialogPanel>().Refresh();
            }, "Larger letters in the new conversation window.");
            Row("cbxStrideView", "Swift Stride (Ctrl+D) view effect", 390, () => c.SwiftStrideView, v => c.SwiftStrideView = v,
                "While Swift Stride is on: a darker screen edge and a slightly wider view.\nNo: neither; the status icon stays.");
        }

        /// <summary>OpenVCO option on GAME FUNCTIONS under "Find NPC": "Drag and drop items  Yes / No" (openvco.json
        /// DragAndDropItems, default No = the original's sticky item move: click to pick up, click to put down, right click /
        /// Escape cancels; UI/ItemPickup.cs). Switching puts a picked-up item back.</summary>
        void DragItemsRow(Transform r)
        {
            var page = r.Find("wnd_gamefun");
            if (page == null) return;
            var c = ClientConfig.Current;
            var anchor = page.Find("cbxFindNpc") as RectTransform;
            if (anchor == null) return;
            var copy = (RectTransform)UnityEngine.Object.Instantiate(anchor.gameObject, page).transform;
            copy.name = "cbxDragItems";
            var wired = copy.Find("hit");
            if (wired != null) UnityEngine.Object.DestroyImmediate(wired.gameObject);
            copy.anchoredPosition = anchor.anchoredPosition - new Vector2(0f, 30f);
            float y = -copy.anchoredPosition.y;
            var caption = UiKit.Label(page, 20, y + 2, 170, 16, "Drag and drop items", 12, Color.white, TextAnchor.MiddleLeft, "lblDragItems");
            caption.raycastTarget = false;
            YesNo(r, "wnd_gamefun/cbxDragItems", () => c.DragAndDropItems, v => { c.DragAndDropItems = v; ItemSlot.CancelHeld(); });
            UiTooltip.Attach(copy, "<color=" + UiTooltip.Yellow + ">Drag and drop items</color>\nNo (as the original): left-click an item to pick it up, left-click where it goes;\nright-click or Escape puts it back. Yes: drag items with the mouse button held.");
        }

        /// <summary>OpenVCO option on GAME FUNCTIONS under "Drag and drop items": "Auto loot  Yes / No" (openvco.json AutoLoot,
        /// default Yes = everything is taken at once, no window, each article with its "[Gain]" notice; No = the original
        /// spoils window that opens on a kill; UI/Panels/LootPanel.cs).</summary>
        void AutoLootRow(Transform r)
        {
            var page = r.Find("wnd_gamefun");
            if (page == null) return;
            var c = ClientConfig.Current;
            var anchor = page.Find("cbxDragItems") as RectTransform;
            if (anchor == null) return;
            var copy = (RectTransform)UnityEngine.Object.Instantiate(anchor.gameObject, page).transform;
            copy.name = "cbxAutoLoot";
            var wired = copy.Find("hit");
            if (wired != null) UnityEngine.Object.DestroyImmediate(wired.gameObject);
            copy.anchoredPosition = anchor.anchoredPosition - new Vector2(0f, 30f);
            float y = -copy.anchoredPosition.y;
            var caption = UiKit.Label(page, 20, y + 2, 170, 16, "Auto loot", 12, Color.white, TextAnchor.MiddleLeft, "lblAutoLoot");
            caption.raycastTarget = false;
            YesNo(r, "wnd_gamefun/cbxAutoLoot", () => c.AutoLoot, v => c.AutoLoot = v);
            UiTooltip.Attach(copy, "<color=" + UiTooltip.Yellow + ">Auto loot</color>\nYes: everything a kill drops goes straight into your bag, no window.\nNo (as the original): a kill opens the spoils window; click an item to take it.");
        }

        /// <summary>OpenVCO option on GAME FUNCTIONS under "Auto loot": "Show firing arcs (OpenVCO)  Yes / No" (openvco.json
        /// ShowFiringArcs, default No). Yes draws faint broadside sectors on the water around the own ship, red while the fire
        /// target is inside one (World/Sea/FiringArcs.cs); 0.70 has the arcs on the minimap only.</summary>
        void FiringArcsRow(Transform r)
        {
            var page = r.Find("wnd_gamefun");
            if (page == null) return;
            var c = ClientConfig.Current;
            var anchor = page.Find("cbxAutoLoot") as RectTransform;
            if (anchor == null) return;
            var copy = (RectTransform)UnityEngine.Object.Instantiate(anchor.gameObject, page).transform;
            copy.name = "cbxFiringArcs";
            var wired = copy.Find("hit");
            if (wired != null) UnityEngine.Object.DestroyImmediate(wired.gameObject);
            copy.anchoredPosition = anchor.anchoredPosition - new Vector2(0f, 30f);
            float y = -copy.anchoredPosition.y;
            var caption = UiKit.Label(page, 20, y + 2, 190, 16, "Show firing arcs (OpenVCO)", 12, Color.white, TextAnchor.MiddleLeft, "lblFiringArcs");
            caption.raycastTarget = false;
            YesNo(r, "wnd_gamefun/cbxFiringArcs", () => c.ShowFiringArcs, v => c.ShowFiringArcs = v);
            UiTooltip.Attach(copy, "<color=" + UiTooltip.Yellow + ">Show firing arcs (OpenVCO)</color>\nAt sea, faint sectors on the water show where each armed side's guns reach:\nas wide as their firing angle, as long as their range. A sector turns red while your target is inside it.\nNot in the original (it shows the arcs on the minimap only).");
        }

        /// <summary>OpenVCO option on GAME FUNCTIONS under "Show firing arcs": "Market price in tooltips  Yes / No" (openvco.json
        /// MarketPriceInTooltips, default Yes): the "Market price" line at the bottom of item tips (UI/MarketQuotes.cs).</summary>
        void MarketPriceRow(Transform r)
        {
            var page = r.Find("wnd_gamefun");
            if (page == null) return;
            var c = ClientConfig.Current;
            var anchor = page.Find("cbxFiringArcs") as RectTransform;
            if (anchor == null) return;
            var copy = (RectTransform)UnityEngine.Object.Instantiate(anchor.gameObject, page).transform;
            copy.name = "cbxMarketPrice";
            var wired = copy.Find("hit");
            if (wired != null) UnityEngine.Object.DestroyImmediate(wired.gameObject);
            copy.anchoredPosition = anchor.anchoredPosition - new Vector2(0f, 30f);
            float y = -copy.anchoredPosition.y;
            var caption = UiKit.Label(page, 20, y + 2, 190, 16, "Market price in tooltips", 12, Color.white, TextAnchor.MiddleLeft, "lblMarketPrice");
            caption.raycastTarget = false;
            YesNo(r, "wnd_gamefun/cbxMarketPrice", () => c.MarketPriceInTooltips, v => c.MarketPriceInTooltips = v);
            UiTooltip.Attach(copy, "<color=" + UiTooltip.Yellow + ">Market price in tooltips</color>\nItem tips end with the article's market price: what it traded for at\nbooths, stalls and the auction lately (OpenVCO Market Prices).");
        }

        /// <summary>OpenVCO option on GAME FUNCTIONS under "Market price in tooltips": "Spoils of the sea  Yes / No" (openvco.json
        /// SeaSpoilsWindow, default Yes): the small list of what a sunk or taken ship left (UI/SeaFinds.cs).</summary>
        void SeaSpoilsRow(Transform r)
        {
            var page = r.Find("wnd_gamefun");
            if (page == null) return;
            var c = ClientConfig.Current;
            var anchor = page.Find("cbxMarketPrice") as RectTransform;
            if (anchor == null) return;
            var copy = (RectTransform)UnityEngine.Object.Instantiate(anchor.gameObject, page).transform;
            copy.name = "cbxSeaSpoils";
            var wired = copy.Find("hit");
            if (wired != null) UnityEngine.Object.DestroyImmediate(wired.gameObject);
            copy.anchoredPosition = anchor.anchoredPosition - new Vector2(0f, 30f);
            float y = -copy.anchoredPosition.y;
            var caption = UiKit.Label(page, 20, y + 2, 190, 16, "Spoils of the sea", 12, Color.white, TextAnchor.MiddleLeft, "lblSeaSpoils");
            caption.raycastTarget = false;
            YesNo(r, "wnd_gamefun/cbxSeaSpoils", () => c.SeaSpoilsWindow, v => c.SeaSpoilsWindow = v);
            UiTooltip.Attach(copy, "<color=" + UiTooltip.Yellow + ">Spoils of the sea</color>\nAfter a sinking or a won boarding a small list shows what the ship left, for ten seconds.\nDrag it by its title. No: the chat lines only.");
        }

        /// <summary>OpenVCO option on GAME FUNCTIONS under "Enable cheats": "Language  English / Deutsch / ..." (openvco.json
        /// Language, Core/Loc.cs). A click shows the next language; OK applies it at once: the windows are retranslated and
        /// the server sends its text in that language from then on. Not in 0.70 (the English build was English only).</summary>
        void LanguageRow(Transform r)
        {
            var page = r.Find("wnd_gamefun");
            if (page == null) return;
            var anchor = page.Find("cbxCheats") as RectTransform;
            if (anchor == null) return;
            var copy = (RectTransform)UnityEngine.Object.Instantiate(anchor.gameObject, page).transform;
            copy.name = "cbxLanguage";
            var wired = copy.Find("hit");
            if (wired != null) UnityEngine.Object.DestroyImmediate(wired.gameObject);
            // under the cheats row and its note line
            copy.anchoredPosition = anchor.anchoredPosition - new Vector2(0f, 50f);
            float y = -copy.anchoredPosition.y;
            var caption = UiKit.Label(page, 20, y + 2, 190, 16, "Language", 12, Color.white, TextAnchor.MiddleLeft, "lblLanguage");
            caption.raycastTarget = false;
            var all = OpenVCO.Formats.I18n.Languages.All;
            int Index(string code)
            {
                for (int i = 0; i < all.Count; i++) if (all[i].Code == OpenVCO.Formats.I18n.Languages.Normalize(code)) return i;
                return 0;
            }
            var t = copy;
            t.sizeDelta = new Vector2(67, 20);
            var list = t.Find("listbox");
            if (list != null) list.gameObject.SetActive(false);
            foreach (var old in t.GetComponentsInChildren<UnityEngine.UI.Text>(true)) old.text = "";
            var hit = UiKit.Image(t, "hit", 0, 0, 67, 20, UiStyle.White, new Color(0, 0, 0, 0), true);
            var label = UiKit.Label(hit.transform, 6, 3, 60, 14, "", 12, Color.white, TextAnchor.UpperLeft, "value");
            label.font = UiStyle.Font; // the languages' own names (简体中文) need CJK glyphs
            label.fontSize = 12;
            var b = hit.gameObject.AddComponent<Button>();
            int value = 0;
            _load.Add(() => { value = Index(ClientConfig.Current.Language); label.text = all[value].Native; });
            _save.Add(() => Loc.Set(all[value].Code));
            b.onClick.AddListener(() => { value = (value + 1) % all.Count; label.text = all[value].Native; });
            UiTooltip.Attach(copy, "<color=" + UiTooltip.Yellow + ">Language</color>\nThe language of the windows and of the server's text (quests, dialogue, Codex).\n" +
                "Translations are machine-made; English wherever one is missing. Not in the original.");
        }

        /// <summary>OpenVCO option on GAME FUNCTIONS under "Market price in tooltips": "Enable cheats (local game only)  Yes / No"
        /// (openvco.json EnableCheats, default No) with a one-line note under it. The local server the game starts (and
        /// Start-Server.cmd) reads the switch from openvco.json (--local-cheats-file) and, while it is Yes, lets the players on
        /// this computer use its GM commands (/money, /go, /devstate ...), from the next command on. Nothing is sent to a
        /// server: other servers' owners decide (their Admin config). Not in 0.70.</summary>
        void CheatsRow(Transform r)
        {
            var page = r.Find("wnd_gamefun");
            if (page == null) return;
            var c = ClientConfig.Current;
            var anchor = page.Find("cbxSeaSpoils") as RectTransform;
            if (anchor == null) return;
            var copy = (RectTransform)UnityEngine.Object.Instantiate(anchor.gameObject, page).transform;
            copy.name = "cbxCheats";
            var wired = copy.Find("hit");
            if (wired != null) UnityEngine.Object.DestroyImmediate(wired.gameObject);
            copy.anchoredPosition = anchor.anchoredPosition - new Vector2(0f, 30f);
            float y = -copy.anchoredPosition.y;
            var caption = UiKit.Label(page, 20, y + 2, 220, 16, "Enable cheats (local game only)", 12, Color.white, TextAnchor.MiddleLeft, "lblCheats");
            caption.raycastTarget = false;
            // the explanation in the sheet's muted caption colour (as the OPERATION camera rows), one line under the row
            var note = UiKit.Label(page, 20, y + 22, 300, 14, "GM commands (/money, /go ...) on the server this PC runs", 11,
                new Color32(178, 173, 138, 255), TextAnchor.MiddleLeft, "noteCheats");
            note.raycastTarget = false;
            YesNo(r, "wnd_gamefun/cbxCheats", () => c.EnableCheats, v => c.EnableCheats = v);
            UiTooltip.Attach(copy, "<color=" + UiTooltip.Yellow + ">Enable cheats (local game only)</color>\n" +
                "Yes: the GM commands (/money, /go, /skill, /give ... and the Quick Start presets)\n" +
                "work in your own offline game, on the server this computer starts. From your next command on.\n" +
                "Other servers never get this switch: their owners decide who may use GM commands.\nNot in the original.");
        }

        void BuildOperation(Transform r)
        {
            var c = ClientConfig.Current;
            CameraRows(r);
            string[] Row(string group) => new[] { "wnd_operating/" + group + "/rbtnLeft", "wnd_operating/" + group + "/rbtnMiddle", "wnd_operating/" + group + "/rbtnRight" };
            Radio(r, Row("wnd_roleChoose"), () => c.ControlSelect, v => c.ControlSelect = v);
            Radio(r, Row("wnd_CameraControll"), () => c.ControlCamera, v => c.ControlCamera = v);
            Radio(r, Row("wnd_MoveControll"), () => c.ControlMove, v => c.ControlMove = v);
            Click(r, "wnd_operating/btnDefault", () =>
            {
                c.ApplyInstallControls();
                foreach (var l in _load) l();
            });
        }
    }
}

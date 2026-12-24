using System;
using System.Collections.Generic;
using OpenVCO.Formats.Ui;
using OpenVCO.Rendering;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace OpenVCO.UI
{
    /// <summary>
    /// Entry point and window manager for the original 2007 UI rebuilt in uGUI.
    /// <code>var w = VcoUi.Open("dlgRoleGoods"); w.On("option1", () => ...); VcoUi.Clicked += (win, control) => ...;</code>
    /// Names: XML window names / file stems (see docs/ui-formats.md in the server repo), control.ini /
    /// interface_main.ini sections, or the screens "login", "charselect", "charcreate", "hud".
    /// One Screen Space Overlay canvas, CanvasScaler at the original 1024x768 reference resolution (matched on height);
    /// z-order = sibling order (opening or clicking a window brings it to the front).
    /// </summary>
    public static class VcoUi
    {
        static UiLibrary _library;
        static VcoUiSprites _sprites;
        static Canvas _canvas;
        static readonly Dictionary<string, VcoWindow> _open = new Dictionary<string, VcoWindow>(StringComparer.OrdinalIgnoreCase);

        /// <summary>(window, control name) for every button / radio / check button click in any window.</summary>
        public static event Action<VcoWindow, string> Clicked;
        public static event Action<VcoWindow> Opened;
        public static event Action<string> Closed;

        /// <summary>Decoded UI definitions of the configured client install (loaded on first use).</summary>
        public static UiLibrary Library => _library ??= UiLibrary.Load(VcoAssets.Instance.Locator);

        /// <summary>True once the UI definitions of the install were found (resource/ini/window/control.ini exists).</summary>
        public static bool Available
        {
            get
            {
                try { return VcoAssets.Instance.Locator.Find("ini/window/control.ini") != null; }
                catch (Exception) { return false; }
            }
        }

        /// <summary>The mouse is over a raycast-target UI element (world clicks should be ignored).</summary>
        public static bool PointerOverUi
        {
            get
            {
                var es = EventSystem.current;
                return es != null && es.IsPointerOverGameObject();
            }
        }

        /// <summary>A text input has keyboard focus (game hotkeys should be ignored).</summary>
        public static bool Typing
        {
            get
            {
                var es = EventSystem.current;
                var go = es != null ? es.currentSelectedGameObject : null;
                var input = go != null ? go.GetComponent<InputField>() : null;
                return input != null && input.isFocused;
            }
        }

        /// <summary>Registers a window built in code so Open/Close/IsOpen treat it like a decoded one.</summary>
        public static VcoWindow Adopt(string windowName, VcoWindow window)
        {
            window.WindowName = windowName;
            _open[windowName] = window;
            window.transform.SetAsLastSibling();
            Opened?.Invoke(window);
            return window;
        }
        public static VcoUiSprites Sprites => _sprites ??= new VcoUiSprites(Library);

        static bool _hudHidden;

        /// <summary>The screenshot / trailer HUD toggle (QA bridge "cine hud 0"): the game windows and HUD are hidden. Disabling
        /// the root canvas alone left its nested override-sorting canvases on screen (the [Upgrade] notice boxes, the 0.70
        /// "Announcement" of a sinking, the sea alert and centre prompt), so a CanvasGroup on the root hides those too. What is
        /// drawn outside this canvas (WorldLabels' plates, bubbles and rising numbers, TownBubbles, FiringArcs, SeaTargetRing, the
        /// move-order marks) reads the flag itself. Only the bridge word sets it, and the bridge runs only with -agentbridge.</summary>
        public static bool HudHidden
        {
            get => _hudHidden;
            set
            {
                _hudHidden = value;
                var canvas = Canvas;
                if (canvas == null) return;
                canvas.enabled = !value;
                var group = canvas.GetComponent<CanvasGroup>();
                if (group == null) group = canvas.gameObject.AddComponent<CanvasGroup>();
                group.alpha = value ? 0f : 1f;
                group.blocksRaycasts = !value;
                group.interactable = !value;
            }
        }
        public static IReadOnlyDictionary<string, VcoWindow> OpenWindows => _open;

        public static Canvas Canvas
        {
            get
            {
                if (_canvas != null) return _canvas;
                var go = new GameObject("VcoUi", typeof(RectTransform));
                UnityEngine.Object.DontDestroyOnLoad(go);
                _canvas = go.AddComponent<Canvas>();
                _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                _canvas.sortingOrder = 100;
                _canvas.pixelPerfect = false;
                var scaler = go.AddComponent<CanvasScaler>();
                scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
                scaler.referenceResolution = new Vector2(VcoUiBuilder.ReferenceWidth, VcoUiBuilder.ReferenceHeight);
                scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
                scaler.matchWidthOrHeight = 1f;
                go.AddComponent<GraphicRaycaster>();
                EnsureEventSystem();
                return _canvas;
            }
        }

        static void EnsureEventSystem()
        {
            if (UnityEngine.Object.FindAnyObjectByType<EventSystem>() != null) return;
            var es = new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
            UnityEngine.Object.DontDestroyOnLoad(es);
        }

        /// <summary>Opens (or raises, if already open) a window by name; null when the name is unknown.</summary>
        public static VcoWindow Open(string windowName)
        {
            if (string.IsNullOrEmpty(windowName)) return null;
            Core.FreezeWatch.Note("open window", windowName);
            if (_open.TryGetValue(windowName, out var existing) && existing != null)
            {
                existing.gameObject.SetActive(true);
                existing.BringToFront();
                return existing;
            }
            UiElement root;
            try { root = Library.Open(windowName); }
            catch (Exception e)
            {
                Debug.LogError("[OpenVCO.UI] building " + windowName + ": " + e);
                return null;
            }
            if (root == null)
            {
                Debug.LogWarning("[OpenVCO.UI] unknown window " + windowName);
                return null;
            }
            var parent = (RectTransform)Canvas.transform;
            VcoWindow window;
            if (root.Source == UiSource.Screen)
            {
                // a screen: full-canvas holder, each part placed (and anchored) on its own, not draggable
                var holder = new GameObject(windowName, typeof(RectTransform));
                var holderRt = (RectTransform)holder.transform;
                holderRt.SetParent(parent, false);
                if (string.Equals(windowName, "hud", StringComparison.OrdinalIgnoreCase))
                {
                    // the HUD docks to the real screen edges
                    holderRt.anchorMin = Vector2.zero;
                    holderRt.anchorMax = Vector2.one;
                    holderRt.offsetMin = holderRt.offsetMax = Vector2.zero;
                }
                else
                {
                    // login / character screens keep their 4:3 composition, centred on wide screens
                    holderRt.anchorMin = new Vector2(0.5f, 0f);
                    holderRt.anchorMax = new Vector2(0.5f, 1f);
                    holderRt.pivot = new Vector2(0.5f, 0.5f);
                    holderRt.sizeDelta = new Vector2(VcoUiBuilder.ReferenceWidth, 0);
                    holderRt.anchoredPosition = Vector2.zero;
                }
                window = holder.AddComponent<VcoWindow>();
                window.WindowName = windowName;
                window.Definition = root;
                window.Draggable = false;
                foreach (var part in root.Children) VcoUiBuilder.Build(part, holderRt, window, Library, Sprites, true);
            }
            else
            {
                window = VcoUiBuilder.BuildWindow(root, windowName, parent, Library, Sprites);
                // movetype="3" windows (sailor bar, auction, routes, rankings, fleets ...) open centred on the screen in the
                // 0.70 client whatever their XML left/top (dlgLeaveExchange says 0,0; audit 74.3)
                // (only windows that state a left/top: the pet bar has movetype 3 without one and docks over the shortcut bar)
                if (root.Properties.TryGetValue("movetype", out var mt) && mt != null && mt.Trim() == "3"
                    && (root.Properties.ContainsKey("left") || root.Properties.ContainsKey("top")))
                {
                    var wrt = (RectTransform)window.transform;
                    wrt.anchorMin = wrt.anchorMax = new Vector2(0.5f, 0.5f);
                    wrt.pivot = new Vector2(0.5f, 0.5f);
                    wrt.anchoredPosition = Vector2.zero;
                }
            }
            window.transform.SetAsLastSibling();
            _open[windowName] = window;
            Opened?.Invoke(window);
            return window;
        }

        public static bool IsOpen(string windowName) => _open.TryGetValue(windowName, out var w) && w != null && w.gameObject.activeSelf;

        /// <summary>Closes (destroys) a window. Returns false when it was not open.</summary>
        public static bool Close(string windowName)
        {
            if (!_open.TryGetValue(windowName, out var w)) return false;
            _open.Remove(windowName);
            if (w != null) UnityEngine.Object.Destroy(w.gameObject);
            Closed?.Invoke(windowName);
            return true;
        }

        /// <summary>Shows/hides without rebuilding.</summary>
        public static void SetVisible(string windowName, bool visible)
        {
            if (_open.TryGetValue(windowName, out var w) && w != null) w.gameObject.SetActive(visible);
        }

        public static void CloseAll()
        {
            foreach (var name in new List<string>(_open.Keys)) Close(name);
        }

        internal static void RaiseClicked(VcoWindow window, string control) => Clicked?.Invoke(window, control);
    }
}

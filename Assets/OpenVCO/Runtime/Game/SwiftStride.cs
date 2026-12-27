using OpenVCO.Core;
using OpenVCO.UI;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace OpenVCO.Game
{
    /// <summary>
    /// Swift Stride (ours, not 0.70: owner's decision 2026-12-26; server ClientSession.SwiftStride.cs): every character can run
    /// at twice the base speed on land, with no cost and no cooldown. A fight ends it (the server says "You are in a fight.").
    /// The switch: the Command window's On Land row (draggable to the shortcut bar, F3 on a new character), Ctrl+D, and a
    /// right-click on its status icon. The client switches at once on the press and sends "SwiftStride 1|0"; the server's
    /// script feed "SwiftStride 1|0" confirms or takes it back. At sea it does nothing and shows nothing.
    /// Icon: Art/SwiftStride/stride_icon4.py, a render of our own Gun Captain's boot (OpenVCO-CompanyModels 3490067,
    /// CC-BY-SA-4.0, "OpenVCO original item models"), painted over; no 0.70 material.
    /// </summary>
    public static class SwiftStride
    {
        public const string Function = "SwiftStride";
        public const string Key = "Ctrl+D";

        public static bool On { get; private set; }

        /// <summary>On and on land: the status icon and the screen effect show.</summary>
        public static bool Shown => On && !UiData.AtSea;

        static Sprite _icon;

        public static Sprite Icon()
        {
            if (_icon != null) return _icon;
            var tex = Resources.Load<Texture2D>("OpenVCO/SwiftStride/icon");
            if (tex == null) return null;
            return _icon = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f));
        }

        public static string Tooltip(bool status)
        {
            string tip = "<color=" + UiTooltip.Yellow + ">" + Core.Loc.Tr("Swift Stride") + "</color>  " + Key + "\n"
                + Core.Loc.Tr("Run twice as fast on land. A fight ends it; switch it on again when the fight is over.");
            if (UiData.AtSea) tip += "\n<color=#ff8060>" + Core.Loc.Tr("It does nothing at sea.") + "</color>";
            if (status) tip += "\n<color=" + UiTooltip.Yellow + ">" + Core.Loc.Tr("Right-click: switch off") + "</color>";
            return tip;
        }

        public static void Toggle() => Set(!On);

        /// <summary>The player's switch: at once here, then the server's word.</summary>
        public static void Set(bool on)
        {
            if (on == On) return;
            On = on;
            Audio.VcoAudio.Click("SE3018");
            SwiftStrideView.Changed(on);
            var c = OpenVCO.Net.NetSession.Instance != null ? OpenVCO.Net.NetSession.Instance.Client : null;
            c?.Command(Function + (on ? " 1" : " 0"));
        }

        /// <summary>The server's script feed "SwiftStride 1|0" (every scene entry, every change, a fight's end of it).</summary>
        public static void FromServer(int value)
        {
            bool on = value == 1;
            if (on == On) return;
            On = on;
            SwiftStrideView.Changed(on);
        }
    }

    /// <summary>A right-click on the Swift Stride status icon switches it off (the only status icon that answers a click).</summary>
    public sealed class SwiftStrideIconClick : MonoBehaviour, IPointerClickHandler
    {
        /// <summary>True while this status icon is Swift Stride's (the buff bar reuses its icons).</summary>
        public System.Func<bool> Active;

        public void OnPointerClick(PointerEventData e)
        {
            if (e.button == PointerEventData.InputButton.Right && Active != null && Active()) SwiftStride.Set(false);
        }
    }

    /// <summary>
    /// What one feels of Swift Stride: under the interface (a canvas below the name labels and the HUD) the screen edge
    /// darkens and the view widens. Switching on gives a short kick (0.35 s: corners 45 % darker, view 7 degrees wider) that
    /// settles in 0.6 s to what stays while it is on (corners 22 % darker, 3 degrees wider); switching off takes it all
    /// back in 0.3 s. No blur, no streaks. Control Panel OPERATION "Swift Stride view effect" off: neither (the status icon
    /// stays). One full-screen image of a small texture, no post-processing, so it runs at every graphics setting.
    /// </summary>
    public sealed class SwiftStrideView : MonoBehaviour
    {
        /// <summary>Darkness at the screen corners and extra field of view: the kick as it comes on, and what stays.</summary>
        public const float KickDark = 0.45f, KickWider = 7f, SteadyDark = 0.22f, SteadyWider = 3f;
        /// <summary>Rise to the kick, the kick's whole length, its settling to the steady level, and the way out.</summary>
        public const float RiseSeconds = 0.1f, KickSeconds = 0.35f, SettleSeconds = 0.6f, OutSeconds = 0.3f;

        static SwiftStrideView _instance;
        RawImage _edge;
        float _onAt = -10f, _offAt = -10f, _offFrom, _dark, _wider, _fovApplied;
        bool _was;
        Camera _cam;

        public static void Changed(bool on)
        {
            Ensure();
        }

        static void Ensure()
        {
            if (_instance != null) return;
            var go = new GameObject("SwiftStrideView");
            DontDestroyOnLoad(go);
            _instance = go.AddComponent<SwiftStrideView>();
        }

        void Awake()
        {
            var canvas = gameObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 40; // under WorldLabels (50) and the HUD (100)
            var node = new GameObject("edge", typeof(RectTransform));
            node.transform.SetParent(transform, false);
            var rt = (RectTransform)node.transform;
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = rt.offsetMax = Vector2.zero;
            _edge = node.AddComponent<RawImage>();
            _edge.texture = EdgeTexture();
            _edge.raycastTarget = false;
            _edge.color = new Color(0, 0, 0, 0);
        }

        /// <summary>Black, its alpha 1 at the corners and falling smoothly to nothing halfway to the middle (no inner line).
        /// The image's alpha times the colour's is the darkening, so the colour's alpha is the darkness at the corners.</summary>
        static Texture2D EdgeTexture()
        {
            const int w = 128, h = 72;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            var px = new Color32[w * h];
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float dx = (x + 0.5f) / w * 2f - 1f, dy = (y + 0.5f) / h * 2f - 1f;
                float r = Mathf.Sqrt(dx * dx + dy * dy) / Mathf.Sqrt(2f); // 1 at the corners, 0.71 at the middle of a side
                float a = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.45f, 1f, r));
                px[y * w + x] = new Color32(0, 0, 0, (byte)Mathf.RoundToInt(a * 255f));
            }
            tex.SetPixels32(px);
            tex.Apply(false, true);
            return tex;
        }

        /// <summary>Share of the kick (1) or of the steady level (0 .. 1 of it) this long after switching on: rise, kick, settle.</summary>
        public static (float Dark, float Wider) Envelope(float since)
        {
            if (since < RiseSeconds)
            {
                float k = Mathf.SmoothStep(0f, 1f, since / RiseSeconds);
                return (k * KickDark, k * KickWider);
            }
            if (since < KickSeconds) return (KickDark, KickWider);
            float s = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((since - KickSeconds) / SettleSeconds));
            return (Mathf.Lerp(KickDark, SteadyDark, s), Mathf.Lerp(KickWider, SteadyWider, s));
        }

        void LateUpdate()
        {
            bool want = SwiftStride.Shown && ClientConfig.Current.SwiftStrideView;
            float now = Time.unscaledTime;
            if (want && !_was) _onAt = now;
            if (!want && _was) { _offAt = now; _offFrom = 1f; }
            _was = want;
            float dark, wider;
            if (want) (dark, wider) = Envelope(now - _onAt);
            else
            {
                // back to nothing from wherever it was, evenly in OutSeconds
                float left = Mathf.Clamp01(1f - (now - _offAt) / OutSeconds) * _offFrom;
                dark = _dark * left; wider = _wider * left;
                if (left <= 0f) { _dark = _wider = 0f; }
            }
            if (want) { _dark = dark; _wider = wider; }
            _edge.color = new Color(0, 0, 0, Mathf.Clamp01(dark));
            _edge.enabled = _edge.color.a > 0.001f;
            // the view widens: added to whatever the camera has, and taken back the same way
            var cam = Camera.main;
            if (cam != _cam) { _cam = cam; _fovApplied = 0f; }
            if (cam == null) return;
            if (!Mathf.Approximately(wider, _fovApplied))
            {
                cam.fieldOfView += wider - _fovApplied;
                _fovApplied = wider;
            }
        }
    }
}

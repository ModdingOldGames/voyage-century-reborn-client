using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace OpenVCO.World
{
    /// <summary>
    /// Keeps the 3D world out of sight until what the first frame shows is loaded, then reveals it at once with a short
    /// fade. A black screen-space cover sits over the world (and the floating name / damage labels, canvas 50) but under the
    /// game UI (canvas 100), so the login box, server list or loading picture stay on top while the scene behind is built.
    /// Each caller holds the cover with a readiness test (the login harbour built, its NPCs and the select characters
    /// loaded); when no hold is left the camera renders a few frames under the cover (first use of every material, shader
    /// variant and texture happens there, not on screen) and the cover fades out. A hold that is still not ready after
    /// <see cref="Timeout"/> seconds is dropped with a log line naming what was pending, so a missing file can't keep the
    /// screen black. OpenVCO behaviour: scenes, ships and characters are built over several frames here, and without the
    /// cover they appeared piece by piece (the ship first, then the harbour, then the people).
    /// </summary>
    public sealed class SceneReveal : MonoBehaviour
    {
        public const float Timeout = 30f;
        public const float FadeSeconds = 0.35f;
        /// <summary>Frames rendered under the cover once everything is ready (material / shader / texture first use).</summary>
        const int WarmFrames = 3;

        sealed class Hold
        {
            public string Key;
            public Func<bool> Ready;
            public Func<string> Pending;
            public float Since;
            /// <summary>Show the loading picture over everything (game UI included) instead of a black cover under it.</summary>
            public bool Picture;
        }

        static SceneReveal _instance;
        readonly List<Hold> _holds = new List<Hold>();
        Image _cover;
        Canvas _canvas;
        CanvasGroup _group;
        RawImage _picture;
        bool _pictureMode;
        float _pictureTry = -1f;
        float _alpha;
        int _warm;
        float _fadeStart = -1f;

        /// <summary>True while the cover hides the world (also while it fades out).</summary>
        public static bool Covered => _instance != null && _instance._alpha > 0.001f;
        /// <summary>True while a hold is still waiting.</summary>
        public static bool Holding => _instance != null && _instance._holds.Count > 0;

        static SceneReveal Ensure()
        {
            if (_instance != null) return _instance;
            var go = new GameObject("[OpenVCO SceneReveal]", typeof(RectTransform));
            DontDestroyOnLoad(go);
            _instance = go.AddComponent<SceneReveal>();
            var canvas = go.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 60; // over the world labels (50) and weather overlays (-50, -60), under the game UI (100)
            _instance._canvas = canvas;
            _instance._group = go.AddComponent<CanvasGroup>();
            _instance._group.blocksRaycasts = false;
            _instance._group.interactable = false;
            var img = new GameObject("cover", typeof(RectTransform)).AddComponent<Image>();
            img.transform.SetParent(go.transform, false);
            var rt = (RectTransform)img.transform;
            rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one; rt.offsetMin = rt.offsetMax = Vector2.zero;
            img.color = Color.black;
            img.raycastTarget = false; // the UI under it is above it anyway; never swallow clicks
            _instance._cover = img;
            _instance.SetAlpha(0f);
            return _instance;
        }

        /// <summary>From the first frame: the start scene's camera shows nothing (Unity's default sky) until the front end's
        /// 3D stage or a game scene takes the cover over.</summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void CoverStart() => Cover("startup", () => LoginStage.Instance != null
            || (OpenVCO.Game.WorldController.Instance != null && OpenVCO.Game.WorldController.Instance.LoadedScene != 0), picture: true);

        /// <summary>Covers the world now and keeps it covered until ready() is true (or the timeout). A hold with the same
        /// key replaces the earlier one. pending() describes what is still loading, for the timeout log.</summary>
        /// picture: until it is ready, show the loading picture over the whole screen, game UI included (the start-up and
        /// login harbour: the login box then appears together with its finished background, never over black).</summary>
        public static void Cover(string key, Func<bool> ready, Func<string> pending = null, bool picture = false)
        {
            var r = Ensure();
            r._holds.RemoveAll(h => h.Key == key);
            r._holds.Add(new Hold { Key = key, Ready = ready, Pending = pending, Since = Time.unscaledTime, Picture = picture });
            r.SetPictureMode(r._holds.Exists(h => h.Picture));
            r.SetAlpha(1f);
            r._warm = 0;
            r._fadeStart = -1f;
        }

        /// <summary>Adds a hold only while the world is still covered (the first reveal of a stage): once the world is on
        /// screen a late part (a character model) comes in by itself instead of blacking the screen out again.</summary>
        public static void Extend(string key, Func<bool> ready, Func<string> pending = null)
        {
            if (!Holding) return;
            Cover(key, ready, pending, _instance._pictureMode);
        }

        /// <summary>Covers the world and fades it in after the warm-up frames (a scene the loading picture already hid
        /// while it was built: the cover takes over from the picture so the first frames are not shown).</summary>
        public static void FadeIn() => Cover("fade-in", () => true);

        /// <summary>Drops every hold and the cover at once (leaving the world for the front end, a re-login).</summary>
        public static void Clear()
        {
            if (_instance == null) return;
            _instance._holds.Clear();
            _instance.SetPictureMode(false);
            _instance.SetAlpha(0f);
            _instance._fadeStart = -1f;
        }

        void SetAlpha(float a)
        {
            _alpha = a;
            if (_cover == null) return;
            _cover.color = Color.black;
            _cover.enabled = a > 0.001f;
            if (_group != null) _group.alpha = a;
            if (_picture != null) _picture.transform.parent.gameObject.SetActive(_pictureMode && a > 0.001f);
        }

        /// <summary>Picture mode: the cover goes over the game UI (canvas 100) and shows the loading picture.</summary>
        void SetPictureMode(bool on)
        {
            _pictureMode = on;
            if (_canvas != null) _canvas.sortingOrder = on ? 200 : 60;
            if (_picture != null) _picture.transform.parent.gameObject.SetActive(on && _alpha > 0.001f);
        }

        /// <summary>The loading picture (with the Reborn logo, UiKit.SetBackdrop), made once the client files can be read.</summary>
        void EnsurePicture()
        {
            if (_picture != null || !_pictureMode || Time.unscaledTime < _pictureTry) return;
            _pictureTry = Time.unscaledTime + 0.25f;
            try
            {
                if (OpenVCO.UI.VcoUi.Canvas == null) return;
                var sprite = OpenVCO.UI.VcoUi.Sprites.LoadingPicture(0, null);
                if (sprite == null) return;
                _picture = OpenVCO.UI.UiKit.Backdrop(transform, sprite, Color.white);
                _picture.transform.parent.SetSiblingIndex(1); // over the black cover
                _picture.transform.parent.gameObject.SetActive(_alpha > 0.001f);
            }
            catch (Exception) { _picture = null; } // assets not ready yet: black until they are
        }

        void Update()
        {
            for (int i = _holds.Count - 1; i >= 0; i--)
            {
                var h = _holds[i];
                bool ready;
                try { ready = h.Ready == null || h.Ready(); }
                catch (Exception e) { Debug.LogWarning("[OpenVCO] reveal '" + h.Key + "': " + e.Message); ready = true; }
                if (ready)
                {
                    if (h.Key != "fade-in") Debug.Log($"[OpenVCO] reveal: {h.Key} ready after {Time.unscaledTime - h.Since:0.00} s");
                    _holds.RemoveAt(i);
                    continue;
                }
                if (Time.unscaledTime - h.Since > Timeout)
                {
                    string what = null;
                    try { what = h.Pending?.Invoke(); } catch (Exception) { }
                    Debug.LogWarning($"[OpenVCO] reveal: {h.Key} still not loaded after {Timeout:0} s, shown anyway" + (string.IsNullOrEmpty(what) ? "" : ": " + what));
                    _holds.RemoveAt(i);
                }
            }
            if (_pictureMode && _holds.Count > 0 && !_holds.Exists(h => h.Picture)) SetPictureMode(false);
            if (_pictureMode && _holds.Count > 0) EnsurePicture();
            if (_holds.Count > 0 || _alpha <= 0.001f) return;
            // everything is in: let the camera draw a few frames under the cover, then fade
            if (_warm < WarmFrames) { _warm++; return; }
            if (_fadeStart < 0f) _fadeStart = Time.unscaledTime;
            float k = Mathf.Clamp01((Time.unscaledTime - _fadeStart) / FadeSeconds);
            SetAlpha(1f - k);
            if (k >= 1f) { _fadeStart = -1f; SetPictureMode(false); }
        }

        void OnDestroy() { if (_instance == this) _instance = null; }
    }
}

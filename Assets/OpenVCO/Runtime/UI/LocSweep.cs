using System.Collections.Generic;
using OpenVCO.Core;
using UnityEngine;
using UnityEngine.UI;

namespace OpenVCO.UI
{
    /// <summary>
    /// Shows every uGUI text in the chosen language (Core/Loc.cs). Each text is watched once: when its text changes the
    /// English is looked up and replaced by the translation (a text no table knows stays as it is). Texts made by UiKit /
    /// VcoFonts are watched when they are made; a scan once a second catches the rest. The English is kept per text, so a
    /// language switch retranslates the open windows. Typed input (InputField text) is never touched.
    /// </summary>
    public sealed class LocSweep : MonoBehaviour
    {
        static LocSweep _instance;
        static readonly HashSet<int> Watched = new HashSet<int>();
        static readonly Dictionary<Text, string> Original = new Dictionary<Text, string>();
        static readonly Dictionary<Text, string> Written = new Dictionary<Text, string>();
        static bool _busy;
        float _next, _prune;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (_instance != null) return;
            var go = new GameObject("OpenVCO.LocSweep");
            DontDestroyOnLoad(go);
            _instance = go.AddComponent<LocSweep>();
            Loc.Changed += Retranslate;
        }

        /// <summary>Starts watching a text (and translates what it shows now).</summary>
        public static void Watch(Text t)
        {
            if (t == null || !Watched.Add(t.GetInstanceID()) || t.GetComponent<LocDone>() != null) return;
            t.RegisterDirtyVerticesCallback(() => OnDirty(t));
            OnDirty(t);
        }

        static void OnDirty(Text t)
        {
            if (_busy || t == null) return;
            string s = t.text;
            if (string.IsNullOrEmpty(s)) return;
            if (IsInput(t)) return;
            if (Written.TryGetValue(t, out var mine) && mine == s) return; // our own text (or a redraw of it)
            FreezeWatch.Note("translate", s);
            string text = Loc.Tr(s);
            if (ReferenceEquals(text, s) || text == s)
            {
                Original.Remove(t); Written.Remove(t);
                if (MissingText.Enabled) Report(t, s);
                return;
            }
            Original[t] = s;
            Written[t] = text;
            _busy = true;
            try { t.text = text; }
            finally { _busy = false; }
        }

        /// <summary>Notes a text shown untranslated, with its window and control (Core/MissingText.cs).</summary>
        static void Report(Text t, string s)
        {
            if (Loc.IsEnglish || Loc.IsTranslated(s)) return;
            int letters = 0;
            foreach (char c in s) if (char.IsLetter(c)) letters++;
            if (letters < 2) return;
            var window = t.GetComponentInParent<VcoWindow>(true);
            MissingText.Add("shown", s, (window != null ? window.WindowName : t.transform.root.name) + "/" + (t.transform.parent != null ? t.transform.parent.name : t.name));
        }

        static readonly Dictionary<int, bool> Input = new Dictionary<int, bool>();

        /// <summary>The text of an input field (what the player types): decided the first time it has text, when the
        /// field is built.</summary>
        static bool IsInput(Text t)
        {
            int id = t.GetInstanceID();
            if (Input.TryGetValue(id, out bool input)) return input;
            var field = t.GetComponentInParent<InputField>(true);
            input = field != null && field.textComponent == t;
            Input[id] = input;
            return input;
        }

        /// <summary>After a language switch: every translated text gets its English back and is looked up again; fonts
        /// follow when Chinese is switched on or off (VcoFonts).</summary>
        static void Retranslate()
        {
            Loc.FillStrings();
            var swap = VcoFonts.Rebuild();
            var texts = FindObjectsByType<Text>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            foreach (var t in texts)
            {
                if (t == null) continue;
                if (swap != null && t.font != null && swap.TryGetValue(t.font, out var font)) VcoFonts.Rebind(t, font);
                if (Original.TryGetValue(t, out var english))
                {
                    Written.Remove(t);
                    Original.Remove(t);
                    _busy = true;
                    try { t.text = english; }
                    finally { _busy = false; }
                }
                if (t.GetComponent<LocDone>() != null) continue;
                if (Watched.Contains(t.GetInstanceID())) OnDirty(t);
                else Watch(t);
            }
        }

        void Update()
        {
            float now = Time.unscaledTime;
            if (now < _next) return;
            _next = now + 1f;
            Loc.FillStrings();
            if (MissingText.Enabled) MissingText.Flush();
            foreach (var t in FindObjectsByType<Text>(FindObjectsInactive.Include, FindObjectsSortMode.None)) Watch(t);
            if (now < _prune) return;
            _prune = now + 30f;
            Prune(Original);
            Prune(Written);
        }

        static void Prune(Dictionary<Text, string> map)
        {
            List<Text> dead = null;
            foreach (var k in map.Keys) if (k == null) (dead ??= new List<Text>()).Add(k);
            if (dead != null) foreach (var k in dead) map.Remove(k);
        }
    }
}

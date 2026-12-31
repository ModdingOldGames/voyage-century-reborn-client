using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using OpenVCO.Core;
using OpenVCO.Formats.Ini;
using UnityEngine;
using static OpenVCO.UI.TimberKit;

namespace OpenVCO.UI
{
    /// <summary>
    /// The effects of the overland expeditions (server docs/design/expeditions.md 6.5, ours): no list of the 0.70 client knows
    /// them, so the server says what they are called, what they do and where they came from ("RoadEffect Effect") before it sends
    /// the row. They borrow the pictures of the client's own states.
    /// </summary>
    public static class RoadEffects
    {
#pragma warning disable 0649 // Filled by JsonUtility
        [Serializable] internal sealed class Effect { public string Key, Title, Text, Why, Icon; public bool Debuff, Road; }
#pragma warning restore 0649

        static readonly Dictionary<string, Effect> Known = new Dictionary<string, Effect>(StringComparer.OrdinalIgnoreCase);

        internal static Effect Of(string key) => key != null && Known.TryGetValue(key, out var e) ? e : null;
        internal static void Take(Effect e) { if (!string.IsNullOrEmpty(e?.Key)) Known[e.Key] = e; }

        /// <summary>Title, what it does, where it came from, and how long it stays.</summary>
        internal static string Tip(Effect e, string left)
        {
            string text = "<color=" + (e.Debuff ? "#FF866F" : UiTooltip.Yellow) + ">" + Loc.Tr(e.Title) + "</color>";
            if (!string.IsNullOrEmpty(e.Why)) text += "\n" + Loc.Tr(e.Why);
            text += "\n" + Loc.Tr(e.Text) + "\n";
            if (!e.Road) return text + left;
            return text + Loc.Tr(e.Debuff ? "Until the end of the expedition" : "Until one hour after the expedition");
        }
    }

    /// <summary>The end of an overland expedition: what the finished road pays, in large figures, and what else comes home.</summary>
    public sealed class RoadDonePanel : UiPanel, IUiInit
    {
#pragma warning disable 0649 // Filled by JsonUtility
        [Serializable] internal sealed class Road { public string Name; public long Experience, All, Silver; public int Steps, Of; public string[] Found, Keeps; }
#pragma warning restore 0649

        const float W = 440, At = 24, Wide = W - 2 * At;
        static readonly Color Ink = TimberYard.Ink, Rust = new Color32(122, 31, 14, 255);

        Road _road;
        RectTransform _body;
        float _shownAt;
        bool _waiting;
        readonly BoardKeys _keys = new BoardKeys();
        readonly Dictionary<string, StringBuilder> _incoming = new Dictionary<string, StringBuilder>();

        internal override bool HasArrows => true;
        internal override void Restyle() { if (Window == null) return; Hide(); _body = null; Dispose(); }
        protected override VcoWindow Build() => Bare("dlgRoadDone", W, 300, 292, 150);

        public void Init() => Ui.Script += (cmd, m) => { if (cmd.Verb == "RoadEffect" || cmd.Verb == "OverlandDone") Receive(cmd); };

        void Receive(OpenVCO.Client.ScriptCommand cmd)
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
            if (w[0] == "Effect") RoadEffects.Take(JsonUtility.FromJson<RoadEffects.Effect>(json));
            else if (w[0] == "Road") Take(JsonUtility.FromJson<Road>(json));
        }

        internal void Take(Road road)
        {
            if (road == null) return;
            _road = road;
            if (!_waiting) Ui.StartCoroutine(AfterTheTalk());
        }

        /// <summary>The beaten man still has his say, in a window that opens a moment later: this one comes when he has done.</summary>
        System.Collections.IEnumerator AfterTheTalk()
        {
            _waiting = true;
            yield return new WaitForSecondsRealtime(0.6f);
            while (Ui.Panel<NpcDialogPanel>().IsOpen) yield return null;
            _waiting = false;
            _keys.Clear();
            _shownAt = Time.unscaledTime;
            if (IsOpen) Refresh(); else Show();
            Audio.VcoAudio.SystemSound(3); // systeminfo.ini [sound] 3: a skill has risen
        }

        internal override bool KeyIn(string key)
        {
            // nothing closes in the first half second: he may still be striking
            if (key == "enter" && Time.unscaledTime - _shownAt < 0.5f) return true;
            if (key == "back") { Hide(); return true; }
            return key == "enter" && _keys.Press(key);
        }

        public override void Refresh()
        {
            if (Window == null || _road == null) return;
            var body = TimberYard.Clean(Window, ref _body, _keys);
            var paper = UiKit.Node(body, "paper", At, 64, Wide, 10);
            float y = 12;
            var big = Write(paper, 8, y, Wide - 16, 46, UiText.Money(_road.Experience), 40, Rust, TextAnchor.MiddleCenter, true, "sum", heading: true);
            Smaller(big, Wide - 16, 24);
            y += 46;
            Write(paper, 8, y, Wide - 16, 20, Loc.Tr("experience for the finished expedition"), 14, Ink, TextAnchor.MiddleCenter);
            y += 26;
            UiKit.Image(paper, "rule", 12, y, Wide - 24, 1, UiStyle.White, new Color32(122, 78, 30, 255)).raycastTarget = false;
            y += 8;
            void Line(string words) => y = Wrapped(paper, 14, y, Wide - 28, words, 14, 19, Ink) + 3;
            Line(string.Format(Loc.Tr("{0} of {1} steps settled on the way"), _road.Steps, _road.Of));
            Line(string.Format(Loc.Tr("The whole expedition: {0} experience, {1} silver"), UiText.Money(_road.All), UiText.Money(_road.Silver)));
            if (_road.Found != null && _road.Found.Length > 0) Line(string.Format(Loc.Tr("Found: {0}"), string.Join(", ", _road.Found.Select(Loc.Tr))));
            if (_road.Keeps != null && _road.Keeps.Length > 0) Line(string.Format(Loc.Tr("Stays with you for an hour after the expedition: {0}"), string.Join(", ", _road.Keeps.Select(Loc.Tr))));
            y += 8;
            paper.sizeDelta = new Vector2(Wide, y);
            Sheet(paper, Wide, y);
            float high = 64 + y + 8 + 34 + 22;
            var w = (RectTransform)Window.transform;
            w.sizeDelta = new Vector2(W, high);
            Frame(body, W, high, null, null);
            Title(body, W, Loc.Tr(_road.Name));
            paper.SetAsLastSibling();
            var ok = Button(body, "btnOk", At + Wide / 4, 64 + y + 8, Wide / 2, 34, Loc.Tr("Good"), Hide);
            _keys.Add(ok.Answer, Hide);
            Timber(body, W, high);
            TimberKit.Close(body, W, Hide, "Close");
            UiDragHandle.Clamp(w);
        }
    }
}

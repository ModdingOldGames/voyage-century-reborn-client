using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace OpenVCO.UI
{
    /// <summary>
    /// dlgMessageBox (298x151, part9 parchment box): wait notices, errors, OK boxes (MBox), Yes/No questions (QBox,
    /// ShowQBox, ShowRequest) and text input (IBox, NIBox). Requests queue; the wait notice shows over them. The server's
    /// boxes (MBox / QBox / ShowQBox) share one window in the 0.70 client and every new one resets it (UILogic_Main, live
    /// 2026-12-06: the bribe question answered from the chat line turned into the server's MBox with the outcome), so a server
    /// box replaces a server box still on screen instead of queueing behind it.
    /// </summary>
    /// <summary>Text of a read-only C3DTEdit (message / amount boxes): ST12, left-aligned, lines at the XML lineheight,
    /// default colour 0xFFFBE7, drawn flat (1.21 audit: team invitation and buy-amount boxes).</summary>
    internal static class TEditText
    {
        public static readonly Color32 TextColor = new Color32(255, 251, 231, 255);

        public static Text Make(Transform parent, float x, float y, float w, float h, string name, float lineHeight = 14)
        {
            var t = UiKit.Label(parent, x, y, w, h, "", 12, TextColor, TextAnchor.UpperLeft, name, true);
            foreach (var fx in t.GetComponents<Shadow>()) UnityEngine.Object.Destroy(fx);
            Pitch(t, lineHeight);
            return t;
        }

        /// <summary>Sets the line spacing so that wrapped lines are lineHeight apart.</summary>
        public static void Pitch(Text t, float lineHeight)
        {
            var f = t.font;
            if (f == null) return;
            float natural = f.dynamic ? f.lineHeight * t.fontSize / Mathf.Max(1, f.fontSize) : f.lineHeight;
            if (natural > 0.01f) t.lineSpacing = lineHeight / natural;
        }
    }

    public sealed class MessageBoxPanel : UiPanel
    {
        sealed class Request
        {
            public string Text;
            public bool Question, Input, Error;
            /// <summary>A question whose Yes can cost something for good: No is lit from the start and Enter means No.</summary>
            public bool NoFirst;
            /// <summary>Error with a Retry button (btnOk = Retry -> Yes, btnCancel = Cancel -> No).</summary>
            public bool Retry;
            public string InputText;
            public Action Yes, No;
            /// <summary>A choice of two things to do and Cancel: the words on the first two buttons, the first one's answer is
            /// Yes / Submit, the second one's Other. Null: an ordinary box.</summary>
            public string First, Second;
            /// <summary>The word on the button that answers No, where "No" or "Cancel" does not say enough ("Not now").</summary>
            public string NoWord;
            public Action<string> Other;
            /// <summary>Closed without an answer (Esc), where that is not the same as No.</summary>
            public Action Closed;
            /// <summary>Longest text to type; 0: as the box has it.</summary>
            public int Limit;
            public UiPanel Owner;
            public Action<string> Submit;
            /// <summary>Sent by the server (MBox, QBox, ShowQBox): replaced by the next server box.</summary>
            public bool Server;
            /// <summary>The Yes command of a server question (to recognise the pirates' bribe box).</summary>
            public string Tag;
            /// <summary>Seconds an OK box stays up before it closes by itself (0: until clicked); set when it is presented.</summary>
            public float AutoClose;
            public float CloseAt;
        }

        readonly Queue<Request> _queue = new Queue<Request>();
        Request _current;
        bool _busy;
        Text _text;
        InputField _input;

        public bool Busy => _busy;

        // ---- the box in ship's timber (with the new conversation window)

        const float W = 380;
        bool _wood;
        RectTransform _body;
        readonly TimberKit.BoardKeys _keys = new TimberKit.BoardKeys();

        /// <summary>A box with a choice is answered with the arrows and Enter; nothing is lit until an arrow is pressed.</summary>
        internal override bool HasArrows => _wood && _keys.Count > 1;
        internal override bool KeyIn(string key)
        {
            // Yes may stand under the mouse that has just pressed Drop: only the arrows choose it for Enter
            if (key == "enter" && _current != null && _current.NoFirst && (_keys.At < 0 || _keys.At != _arrowAt)) { Answer(false); return true; }
            bool used = _keys.Press(key == "left" ? "up" : key == "right" ? "down" : key);
            if (key != "enter") _arrowAt = _keys.At;
            return used;
        }

        /// <summary>The board the arrows chose, -1 for none.</summary>
        int _arrowAt = -1;

        internal override void Restyle() { if (Window != null && _current == null && !_busy) { Hide(); Dispose(); } }

        VcoWindow BuildTimber()
        {
            var w = TimberKit.Bare("dlgMessageBox", W, 200, 0, 0);
            w.Draggable = true;
            _input = TimberKit.Entry((RectTransform)w.transform, "inputText", 60, 0, W - 120, false, 0);
            w.Add("inputText", (RectTransform)_input.transform);
            TimberKit.OnEnter(_input, () => Answer(true));
            return w;
        }

        /// <summary>Lays the box for one text: as high as its words, with the boards that answer it.</summary>
        void Lay(string words, bool input, string yes, string no, string other = null)
        {
            var w = (RectTransform)Window.transform;
            if (_body != null) { _body.gameObject.SetActive(false); UnityEngine.Object.Destroy(_body.gameObject); }
            _keys.Clear();
            _arrowAt = -1;
            _body = UiKit.Stretch(w, "body");
            const float at = 25, wide = W - 2 * at;
            float y = TimberKit.Inner + 8;
            var paper = UiKit.Node(_body, "paper", at, y, wide, 60);
            _text = TimberKit.Write(paper, 14, 9, wide - 28, 40, Core.Loc.Tr(words), 16, new Color32(43, 28, 14, 255), TextAnchor.UpperLeft, false, "message", pitch: 21);
            _text.supportRichText = true;
            _text.text = _text.text.Replace("#ff8060", "#8e1c10").Replace("#b2ad8a", "#5e4a30");
            float high = _text.preferredHeight;
            if (high > 340) // a long error (server start-up, missing files) gets smaller letters instead of leaving the screen
            {
                _text.resizeTextForBestFit = true;
                _text.resizeTextMinSize = 9;
                _text.resizeTextMaxSize = 16;
                _text.verticalOverflow = VerticalWrapMode.Truncate;
                high = 340;
            }
            high = Mathf.Max(42, high);
            _text.rectTransform.sizeDelta = new Vector2(wide - 28, high);
            if (_text.preferredHeight < 24) _text.alignment = TextAnchor.MiddleCenter;
            paper.sizeDelta = new Vector2(wide, high + 18);
            TimberKit.Sheet(paper, wide, high + 18);
            y += high + 26;
            _input.gameObject.SetActive(input);
            if (input)
            {
                ((RectTransform)_input.transform).anchoredPosition = new Vector2(60, -y);
                y += 38;
            }
            if (yes != null)
            {
                float each = other != null ? (wide - 16) / 3 : no != null ? wide / 2 - 4 : 166;
                var plank = TimberKit.Button(_body, "btnOk", no != null ? at : (W - each) / 2, y, each, 32, Core.Loc.Tr(yes), () => Answer(true));
                _keys.Add(plank.Answer, () => Answer(true));
                Window.Know(plank.Face);
                if (other != null)
                {
                    plank = TimberKit.Button(_body, "btnOther", at + each + 8, y, each, 32, Core.Loc.Tr(other), AnswerOther);
                    _keys.Add(plank.Answer, AnswerOther);
                    Window.Know(plank.Face);
                }
                if (no != null)
                {
                    plank = TimberKit.Button(_body, "btnCancel", W - at - each, y, each, 32, Core.Loc.Tr(no), () => Answer(false));
                    _keys.Add(plank.Answer, () => Answer(false));
                    Window.Know(plank.Face);
                }
                y += 36;
            }
            y += TimberKit.Inner + 4;
            TimberKit.Frame(_body, W, y, null, null);
            TimberKit.Timber(_body, W, y);
            _body.SetAsFirstSibling();
            w.sizeDelta = new Vector2(W, y);
            var canvas = (RectTransform)w.parent;
            w.anchoredPosition = new Vector2((canvas.rect.width - W) / 2, -(canvas.rect.height - y) / 2);
        }

        protected override VcoWindow Build()
        {
            _wood = NpcDialogPanel.New;
            if (_wood) return BuildTimber();
            var w = OpenXml("dlgMessageBox", centre: true);
            if (w == null) w = UiKit.Panel("dlgMessageBox", "", 298, 151, closable: false);
            w.Draggable = true;
            foreach (string n in new[] { "edInfo", "edInfoIBox", "edError" }) w.SetVisible(n, false);
            // edInfo (10,29 277x75, viewrect 2,2-275,72, ST12, lineheight 14): left-aligned 0xFFFBE7 text, no shadow
            _text = TEditText.Make(w.transform, 12, 31, 273, 70, "message");
            _input = w.Get<InputField>("inputText");
            if (_input == null)
            {
                _input = UiKit.Input(w.transform, 81, 84, 120, 21);
                w.Add("inputText", (RectTransform)_input.transform);
            }
            if (w.Find("btnOk") == null) w.Add("btnOk", (RectTransform)UiKit.Button(w.transform, 62, 116, 65, 22, "Yes", null, "btnOk").transform);
            if (w.Find("btnCancel") == null) w.Add("btnCancel", (RectTransform)UiKit.Button(w.transform, 158, 116, 65, 22, "Cancel", null, "btnCancel").transform);
            w.On("btnOk", () => Answer(true));
            w.On("btnCancel", () => Answer(false));
            if (w.Find("btnOther") == null) w.Add("btnOther", (RectTransform)UiKit.Button(w.transform, 116, 116, 65, 22, "", AnswerOther, "btnOther").transform);
            _input.onEndEdit.AddListener(_ =>
            {
                var kb = UnityEngine.InputSystem.Keyboard.current;
                if (kb != null && (kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame)) Answer(true);
            });
            return w;
        }

        public void Info(string text, Action ok = null) => Enqueue(new Request { Text = text, Yes = ok });

        /// <summary>A server box (MBox / QBox / ShowQBox): replaces the server box on screen, else queues.</summary>
        public void ServerBox(string text, bool question, Action yes, Action no = null, string tag = null, float autoClose = 0f, string okWord = null)
        {
            var r = new Request { Text = text, Question = question, Yes = yes, No = no, Server = true, Tag = tag, AutoClose = question ? 0f : autoClose, First = okWord };
            if (_current != null && _current.Server)
            {
                _current = r;
                if (!_busy) Present();
                return;
            }
            Enqueue(r);
        }

        /// <summary>Closes (without answering) the server question whose Yes command starts with &lt;paramref name="prefix"/&gt;,
        /// on screen or queued (SeaEvent BribeClosed: the server resolved the pirates' demand another way).</summary>
        public void CloseServerQuestion(string prefix)
            => CancelMatching(r => r.Server && r.Question && r.Tag != null && r.Tag.StartsWith(prefix, StringComparison.Ordinal));

        /// <summary>Closes (without answering) the server box with this tag, on screen or queued.</summary>
        internal void CloseServerBox(string tag) => CancelMatching(r => r.Server && r.Tag == tag);

        internal void CancelQuestions(UiPanel owner) => CancelMatching(r => r.Owner == owner);

        void CancelMatching(Func<Request, bool> match)
        {
            if (_queue.Count > 0)
            {
                var keep = new List<Request>(_queue);
                _queue.Clear();
                foreach (var r in keep) if (!match(r)) _queue.Enqueue(r);
            }
            if (_current != null && match(_current))
            {
                _current = null;
                if (!_busy) Next();
            }
        }

        public void Ask(string text, Action yes, Action no = null, UiPanel owner = null, Action closed = null, bool noFirst = false, string yesWord = null, string noWord = null) =>
            Enqueue(new Request { Text = text, Question = true, Yes = yes, No = no, Owner = owner, Closed = closed, NoFirst = noFirst, First = yesWord, NoWord = noWord });

        public void Prompt(string text, string initial, Action<string> submit, Action cancel = null, int limit = 0) =>
            Enqueue(new Request { Text = text, Input = true, InputText = initial, Submit = submit, No = cancel, Limit = limit });

        /// <summary>Two things to do and Cancel. With an amount to type (<paramref name="initial"/>) both get what was typed.</summary>
        public void Choose(string text, string initial, string first, Action<string> onFirst, string second, Action<string> onSecond) =>
            Enqueue(new Request { Text = text, Question = initial == null, Input = initial != null, InputText = initial, First = first, Second = second,
                Yes = () => onFirst(""), Submit = onFirst, Other = onSecond });

        public void ShowError(string text, Action ok)
        {
            if (_current != null && _current.Error) return;
            _queue.Clear();
            _current = null;
            Enqueue(new Request { Text = text, Error = true, Yes = ok });
        }

        /// <summary>An error box with Retry / Cancel (the local server is not running yet).</summary>
        public void ShowError(string text, Action cancel, Action retry)
        {
            if (_current != null && _current.Error) return;
            _queue.Clear();
            _current = null;
            Enqueue(new Request { Text = text, Error = true, Retry = true, Yes = retry, No = cancel });
        }

        public void ShowBusy(string text, string status)
        {
            _busy = true;
            Show();
            if (_wood)
            {
                Lay(Core.Loc.Tr(text ?? "Please wait...") + (string.IsNullOrEmpty(status) ? "" : "\n<color=#b2ad8a>" + Core.Loc.Tr(status) + "</color>"), false, null, null);
                return;
            }
            _text.text = (text ?? "Please wait...") + (string.IsNullOrEmpty(status) ? "" : "\n<color=#b2ad8a>" + status + "</color>");
            Window.SetVisible("btnOther", false);
            Window.SetVisible("btnOk", false);
            Window.SetVisible("btnCancel", false);
            _input.gameObject.SetActive(false);
        }

        public void EndBusy()
        {
            if (!_busy) return;
            _busy = false;
            if (_current != null) Present();
            else if (_queue.Count > 0) Next();
            else Hide();
        }

        void Enqueue(Request r)
        {
            // a request still "current" while the window is not on screen (destroyed with a scene, hidden before OnHide
            // answered it) would hold every later box back: it is dropped (SKILL-04/05)
            if (_current != null && !_busy && !IsOpen) _current = null;
            _queue.Enqueue(r);
            if (_current == null && !_busy) Next();
        }

        void Next()
        {
            _current = _queue.Count > 0 ? _queue.Dequeue() : null;
            if (_current == null) { Hide(); return; }
            Present();
        }

        /// <summary>An OK box with a time limit (the pirates' bribe outcome) closes by itself, like the 0.70 notices; its line
        /// is in the system messages as well.</summary>
        public override void Tick()
        {
            var r = _current;
            if (r != null && !_busy && r.CloseAt > 0f && Time.unscaledTime >= r.CloseAt) Answer(true);
        }

        void Present()
        {
            Show();
            var r = _current;
            r.CloseAt = r.AutoClose > 0f ? Time.unscaledTime + r.AutoClose : 0f;
            if (_wood)
            {
                bool two = r.Question || r.Input || r.Retry;
                Lay(r.Text ?? "", r.Input, r.First ?? (r.Retry ? "Retry" : r.Question ? "Yes" : "OK"), !two ? null : r.NoWord ?? (r.First == null && r.Question ? "No" : "Cancel"), r.Second);
                if (r.NoFirst) _keys.Light(_keys.Count - 1);
                if (r.Input)
                {
                    _input.characterLimit = r.Limit;
                    _input.text = r.InputText ?? "";
                    _input.ActivateInputField();
                }
                return;
            }
            _text.text = r.Text ?? "";
            // long errors (server start-up, missing files) shrink to fit the parchment instead of running off it
            _text.resizeTextForBestFit = r.Error;
            _text.resizeTextMinSize = 8;
            _text.resizeTextMaxSize = 12;
            Window.SetVisible("btnOk", true);
            Window.SetVisible("btnCancel", r.Question || r.Input || r.Retry);
            // the 0.70 server box keeps its "Yes" caption on the single button of an MBox (live 2026-12-06, bribe outcome)
            Window.SetVisible("btnOther", r.Second != null);
            Window.SetText("btnOther", r.Second ?? "");
            Window.SetText("btnOk", r.First ?? (r.Retry ? "Retry" : r.Question || (r.Server && Client070Dialogs.Available) ? "Yes" : "OK"));
            // the 0.70 question box answers Yes / Cancel and reads left to right (capture 60-encounter-bribe)
            Window.SetText("btnCancel", r.NoWord ?? (r.First == null && r.Question && !Client070Dialogs.Available ? "No" : "Cancel"));
            _text.alignment = TextAnchor.UpperLeft;
            var ok = Window.Find("btnOk");
            if (ok != null) ok.anchoredPosition = new Vector2(r.Second != null ? 30 : r.Question || r.Input || r.Retry ? 62 : 116, ok.anchoredPosition.y);
            var cancel = Window.Find("btnCancel");
            if (cancel != null) cancel.anchoredPosition = new Vector2(r.Second != null ? 202 : 158, cancel.anchoredPosition.y);
            _input.gameObject.SetActive(r.Input);
            if (r.Input)
            {
                _input.text = r.InputText ?? "";
                _input.ActivateInputField();
                // edInfoIBox: the same origin, 30 px high above the input box
                _text.rectTransform.sizeDelta = new Vector2(273, 30);
            }
            else _text.rectTransform.sizeDelta = new Vector2(273, 70);
        }

        /// <summary>
        /// The box was closed from outside (Esc / CloseTopmost, its close button, a scene change): the question on screen
        /// counts as cancelled. Without this the request stayed "current" behind a hidden window and every later box only
        /// queued behind it, so the Skill Tutor's Learn / Upgrade questions never appeared (Soldier96 rc6 SKILL-04/05).
        /// </summary>
        protected override void OnHide()
        {
            var r = _current;
            _current = null;
            _busy = false;
            if (r != null)
            {
                try { if (r.Closed != null) r.Closed(); else if (r.Input) r.No?.Invoke(); else if (r.Question || r.Retry) r.No?.Invoke(); }
                catch (Exception e) { Debug.LogException(e); }
            }
            // the next queued box comes up in its place
            if (_queue.Count > 0) Next();
        }

        void AnswerOther()
        {
            if (_busy || _current == null) return;
            var r = _current;
            _current = null;
            try { r.Other?.Invoke(r.Input ? _input.text : ""); }
            catch (Exception e) { Debug.LogException(e); }
            if (_current == null) Next();
        }

        void Answer(bool yes)
        {
            if (_busy) return;
            var r = _current;
            _current = null;
            if (r != null)
            {
                try
                {
                    if (r.Input) { if (yes) r.Submit?.Invoke(_input.text); else r.No?.Invoke(); }
                    else if (yes) r.Yes?.Invoke();
                    else r.No?.Invoke();
                }
                catch (Exception e) { Debug.LogException(e); }
            }
            // the answer may have asked the next question already (a price asked again): that one stays
            if (_current == null) Next();
        }
    }
}

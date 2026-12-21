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
            /// <summary>Error with a Retry button (btnOk = Retry -> Yes, btnCancel = Cancel -> No).</summary>
            public bool Retry;
            public string InputText;
            public Action Yes, No;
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

        protected override VcoWindow Build()
        {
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
            _input.onEndEdit.AddListener(_ =>
            {
                var kb = UnityEngine.InputSystem.Keyboard.current;
                if (kb != null && (kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame)) Answer(true);
            });
            return w;
        }

        public void Info(string text, Action ok = null) => Enqueue(new Request { Text = text, Yes = ok });

        /// <summary>A server box (MBox / QBox / ShowQBox): replaces the server box on screen, else queues.</summary>
        public void ServerBox(string text, bool question, Action yes, Action no = null, string tag = null, float autoClose = 0f)
        {
            var r = new Request { Text = text, Question = question, Yes = yes, No = no, Server = true, Tag = tag, AutoClose = question ? 0f : autoClose };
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

        public void Ask(string text, Action yes, Action no = null, UiPanel owner = null) =>
            Enqueue(new Request { Text = text, Question = true, Yes = yes, No = no, Owner = owner });

        public void Prompt(string text, string initial, Action<string> submit, Action cancel = null) =>
            Enqueue(new Request { Text = text, Input = true, InputText = initial, Submit = submit, No = cancel });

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
            _text.text = (text ?? "Please wait...") + (string.IsNullOrEmpty(status) ? "" : "\n<color=#b2ad8a>" + status + "</color>");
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
            _text.text = r.Text ?? "";
            // long errors (server start-up, missing files) shrink to fit the parchment instead of running off it
            _text.resizeTextForBestFit = r.Error;
            _text.resizeTextMinSize = 8;
            _text.resizeTextMaxSize = 12;
            Window.SetVisible("btnOk", true);
            Window.SetVisible("btnCancel", r.Question || r.Input || r.Retry);
            // the 0.70 server box keeps its "Yes" caption on the single button of an MBox (live 2026-12-06, bribe outcome)
            Window.SetText("btnOk", r.Retry ? "Retry" : r.Question || (r.Server && Client070Dialogs.Available) ? "Yes" : "OK");
            // the 0.70 question box answers Yes / Cancel and reads left to right (capture 60-encounter-bribe)
            Window.SetText("btnCancel", r.Question && !Client070Dialogs.Available ? "No" : "Cancel");
            _text.alignment = TextAnchor.UpperLeft;
            var ok = Window.Find("btnOk");
            if (ok != null) ok.anchoredPosition = new Vector2(r.Question || r.Input || r.Retry ? 62 : 116, ok.anchoredPosition.y);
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
                try { if (r.Input) r.No?.Invoke(); else if (r.Question || r.Retry) r.No?.Invoke(); }
                catch (Exception e) { Debug.LogException(e); }
            }
            // the next queued box comes up in its place
            if (_queue.Count > 0) Next();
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
            Next();
        }
    }
}

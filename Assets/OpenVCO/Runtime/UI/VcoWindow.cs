using System;
using System.Collections.Generic;
using OpenVCO.Formats.Ui;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace OpenVCO.UI
{
    /// <summary>
    /// One open window built from a decoded definition (or by code). Raises <see cref="Clicked"/> with the control name for
    /// every button / radio / check button, lets game code bind handlers and set texts by control name, and handles drag +
    /// bring-to-front on its background. Unbound close buttons (btnClose, btnQuit, btnCloseWindow, BtnOK of info boxes)
    /// raise <see cref="CloseRequested"/> (game panels hide themselves) or, with no listener, destroy the window.
    /// </summary>
    public sealed class VcoWindow : MonoBehaviour, IPointerDownHandler, IBeginDragHandler, IDragHandler, IEndDragHandler
    {
        static readonly HashSet<string> CloseNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            { "btnClose", "btnQuit", "btnCloseWindow", "BtnClose", "close" };

        readonly Dictionary<string, RectTransform> _controls = new Dictionary<string, RectTransform>(StringComparer.OrdinalIgnoreCase);
        readonly Dictionary<string, Action> _handlers = new Dictionary<string, Action>(StringComparer.OrdinalIgnoreCase);
        Vector2 _dragOffset;

        /// <summary>Name it was opened with (VcoUi.Open argument).</summary>
        public string WindowName { get; internal set; }
        public UiElement Definition { get; internal set; }
        /// <summary>Drag the window by its background (off for full-screen screens and HUD parts). Only honoured when the
        /// "draggable windows" option is on (ClientConfig.DraggableWindows); otherwise, as in the original, a drag that
        /// starts on a window orbits the camera.</summary>
        public bool Draggable { get; set; } = true;

        /// <summary>A window moves with a drag of any button but the camera button (that one orbits, as in the original), or
        /// with every button when the "draggable windows" option is on.</summary>
        bool CanDrag(PointerEventData.InputButton button) => Draggable && (Core.ClientConfig.Current.DraggableWindows || UiDragHandle.MovesWindows(button));
        bool _moving;
        bool _orbiting;

        /// <summary>Control name of the clicked button/radio/check button.</summary>
        public event Action<string> Clicked;
        /// <summary>Control name and new text of an edited input box (on end edit).</summary>
        public event Action<string, string> TextSubmitted;
        /// <summary>A close button was pressed; when nobody listens the window is destroyed.</summary>
        public event Action CloseRequested;

        public IReadOnlyDictionary<string, RectTransform> Controls => _controls;

        internal void Register(string controlName, RectTransform rt)
        {
            if (!string.IsNullOrEmpty(controlName) && !_controls.ContainsKey(controlName)) _controls[controlName] = rt;
        }

        /// <summary>Registers a code-built control so Find/SetText/On work for it like for decoded ones.</summary>
        public void Add(string controlName, RectTransform rt)
        {
            if (!string.IsNullOrEmpty(controlName)) _controls[controlName] = rt;
        }

        internal void RaiseClick(string controlName)
        {
            bool handled = controlName != null && _handlers.TryGetValue(controlName, out var h);
            if (handled) _handlers[controlName]?.Invoke();
            Clicked?.Invoke(controlName);
            VcoUi.RaiseClicked(this, controlName);
            if (!handled && controlName != null && CloseNames.Contains(controlName)) RequestClose();
        }

        internal void RaiseSubmit(string controlName, string text) => TextSubmitted?.Invoke(controlName, text);

        public void RequestClose()
        {
            if (CloseRequested != null) CloseRequested();
            else Close();
        }

        /// <summary>Binds a handler to a control's click (replaces an earlier binding for the same control).</summary>
        public void On(string controlName, Action handler) => _handlers[controlName] = handler;

        /// <summary>A control made in code, so that it is found by its name like those of a definition file.</summary>
        internal void Know(Component control) => _controls[control.name] = (RectTransform)control.transform;

        public RectTransform Find(string controlName) => _controls.TryGetValue(controlName, out var rt) ? rt : null;

        public T Get<T>(string controlName) where T : Component
        {
            var rt = Find(controlName);
            return rt != null ? rt.GetComponentInChildren<T>(true) : null;
        }

        /// <summary>Sets the caption of a label / button or the text of an input box.</summary>
        public bool SetText(string controlName, string text)
        {
            var rt = Find(controlName);
            if (rt == null) return false;
            var input = rt.GetComponent<InputField>();
            if (input != null) { input.text = text ?? string.Empty; return true; }
            var label = rt.GetComponentInChildren<Text>(true);
            if (label == null)
            {
                // a text area decoded without a label (dlgCompose mlboxMakeIntro / mlboxIntroL / mlboxIntroR): give it one
                if (string.IsNullOrEmpty(text)) return true;
                label = UiKit.Label(rt, 4, 3, Mathf.Max(8f, rt.rect.width - 8), Mathf.Max(8f, rt.rect.height - 6), "", 12, UiStyle.Text, TextAnchor.UpperLeft, "text");
                var lr = label.rectTransform;
                lr.anchorMin = Vector2.zero; lr.anchorMax = Vector2.one;
                lr.offsetMin = new Vector2(4, 3); lr.offsetMax = new Vector2(-4, -3);
                label.horizontalOverflow = HorizontalWrapMode.Wrap;
                label.verticalOverflow = VerticalWrapMode.Truncate;
                label.supportRichText = true;
                label.raycastTarget = false;
            }
            label.text = text ?? string.Empty;
            return true;
        }

        public string GetText(string controlName)
        {
            var rt = Find(controlName);
            if (rt == null) return null;
            var input = rt.GetComponent<InputField>();
            if (input != null) return input.text;
            var label = rt.GetComponentInChildren<Text>(true);
            return label != null ? label.text : null;
        }

        public void SetVisible(string controlName, bool visible)
        {
            var rt = Find(controlName);
            if (rt != null) rt.gameObject.SetActive(visible);
        }

        public void SetInteractable(string controlName, bool interactable)
        {
            var rt = Find(controlName);
            var selectable = rt != null ? rt.GetComponent<Selectable>() : null;
            if (selectable != null) selectable.interactable = interactable;
        }

        /// <summary>After this window came to the front: a window laid over a part of it (the bag in the booth) follows.</summary>
        public Action Raised;

        public void BringToFront()
        {
            transform.SetAsLastSibling();
            Raised?.Invoke();
        }

        public void Close() => VcoUi.Close(WindowName);

        void OnDisable()
        {
            if (_orbiting) Game.WorldController.SetCameraDragging(false);
            _orbiting = false;
        }

        public void OnPointerDown(PointerEventData eventData) => BringToFront();

        public void OnBeginDrag(PointerEventData eventData)
        {
            _orbiting = false;
            _moving = CanDrag(eventData.button);
            if (!_moving)
            {
                // the original passes mouse drags through its windows to the 3D view (second audit section 28)
                // ... but not while an icon is carried, nor from an icon cell (SKILL-01: dragging icons turned the camera)
                var from = eventData.pointerPressRaycast.gameObject;
                _orbiting = Game.WorldController.Instance != null && GameUi.Instance != null && GameUi.Instance.Screen is HudScreen
                    && ButtonIndex(eventData.button) == Core.VcoInput.CameraButton
                    && ItemSlot.Dragging == null && (from == null || from.GetComponentInParent<ItemSlot>() == null);
                if (_orbiting) Game.WorldController.SetCameraDragging(true);
                return;
            }
            var rt = (RectTransform)transform;
            if (RectTransformUtility.ScreenPointToLocalPointInRectangle((RectTransform)rt.parent, eventData.position, eventData.pressEventCamera, out var local))
                _dragOffset = rt.anchoredPosition - local;
        }

        static int ButtonIndex(PointerEventData.InputButton b) => b == PointerEventData.InputButton.Right ? 2 : b == PointerEventData.InputButton.Middle ? 1 : 0;

        public void OnEndDrag(PointerEventData eventData)
        {
            if (_orbiting) Game.WorldController.SetCameraDragging(false);
            _orbiting = false;
            _moving = false;
        }

        public void OnDrag(PointerEventData eventData)
        {
            if (_orbiting)
            {
                var cam = Camera.main != null ? Camera.main.GetComponent<CameraRig.OrbitCamera>() : null;
                if (cam != null) cam.Orbit(eventData.delta);
                return;
            }
            if (!_moving) return;
            var rt = (RectTransform)transform;
            var parent = (RectTransform)rt.parent;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(parent, eventData.position, eventData.pressEventCamera, out var local)) return;
            rt.anchoredPosition = local + _dragOffset;
            UiDragHandle.Clamp(rt);
        }
    }
}

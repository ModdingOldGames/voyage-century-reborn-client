using System;
using UnityEngine;
using UnityEngine.EventSystems;

namespace OpenVCO.UI
{
    /// <summary>
    /// The DragBox of the original's multi-line list boxes (wn_3dwnd tMultiListBox; control.ini "DragBox = ...",
    /// "DragBox.MoveType = 2"), used by the chat history (Other_00000241_Other_00000366, grip at the upper-right corner,
    /// "DragBox.MoveRight") and the system message history (Other_00000241_Other_00000367, upper-left, "DragBox.MoveLeft").
    /// A drag on the grip moves the list's top edge with the pointer (FUN_1008e800 sets RectWork.top to the mouse y): the
    /// bottom stays where it is, the width never changes, the visible lines follow the height (height / LineHeight,
    /// FUN_1008e560), and the height never drops below the list's buttons plus its scroll bar (FUN_1008e740). There is no
    /// step: the edge follows the pointer pixel by pixel.
    /// </summary>
    public sealed class UiResizeGrip : MonoBehaviour, IBeginDragHandler, IDragHandler, IEndDragHandler
    {
        /// <summary>Current height (reference pixels).</summary>
        public Func<float> Height;
        /// <summary>Applies a new height (already clamped to Min..Max).</summary>
        public Action<float> Resize;
        /// <summary>The drag ended (remember the size).</summary>
        public Action Done;
        public float Min, Max;
        bool _active;
        float _start, _startY;

        public static UiResizeGrip Attach(GameObject on, float min, float max, Func<float> height, Action<float> resize, Action done)
        {
            var g = on.GetComponent<UiResizeGrip>() ?? on.AddComponent<UiResizeGrip>();
            g.Min = min;
            g.Max = max;
            g.Height = height;
            g.Resize = resize;
            g.Done = done;
            return g;
        }

        public void OnBeginDrag(PointerEventData e)
        {
            // the camera button keeps turning the camera, as on the rest of the interface
            _active = Height != null && Resize != null && UiDragHandle.MovesWindows(e.button);
            if (!_active) return;
            _start = Height();
            _startY = e.position.y;
        }

        public void OnDrag(PointerEventData e)
        {
            if (!_active) return;
            var canvas = GetComponentInParent<Canvas>();
            float scale = canvas != null && canvas.rootCanvas.scaleFactor > 0f ? canvas.rootCanvas.scaleFactor : 1f;
            // screen y grows upwards: dragging the top edge up makes the list taller
            float h = Mathf.Round(Mathf.Clamp(_start + (e.position.y - _startY) / scale, Min, Max));
            Resize(h);
        }

        public void OnEndDrag(PointerEventData e)
        {
            if (!_active) return;
            _active = false;
            Done?.Invoke();
        }
    }
}

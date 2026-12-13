using OpenVCO.Core;
using UnityEngine;
using UnityEngine.EventSystems;

namespace OpenVCO.UI
{
    /// <summary>
    /// Lets the player move a HUD part or a notice window (chat history, System Broadcast) with a drag that does not start
    /// with the camera button (that one still turns the camera, as in the original). The part stays inside the screen and,
    /// with a <see cref="SaveKey"/>, comes back where it was left (ClientConfig.WindowPlaces).
    /// </summary>
    public sealed class UiDragHandle : MonoBehaviour, IBeginDragHandler, IDragHandler, IEndDragHandler
    {
        public RectTransform Target;
        public string SaveKey;
        Vector2 _offset;
        bool _moving;
        GameObject _forward;

        public static UiDragHandle Attach(GameObject on, RectTransform target, string saveKey)
        {
            var h = on.GetComponent<UiDragHandle>() ?? on.AddComponent<UiDragHandle>();
            h.Target = target;
            h.SaveKey = saveKey;
            h.Restore();
            return h;
        }

        /// <summary>A drag with any button but the camera button moves windows.</summary>
        public static bool MovesWindows(PointerEventData.InputButton button)
        {
            int index = button == PointerEventData.InputButton.Right ? 2 : button == PointerEventData.InputButton.Middle ? 1 : 0;
            return index != VcoInput.CameraButton;
        }

        void Restore()
        {
            if (Target == null || string.IsNullOrEmpty(SaveKey)) return;
            var place = ClientConfig.Current.WindowPlace(SaveKey);
            if (place == null) return;
            Target.anchoredPosition = new Vector2(place.X, place.Y);
            Clamp(Target);
        }

        public void OnBeginDrag(PointerEventData e)
        {
            _moving = Target != null && MovesWindows(e.button);
            if (!_moving)
            {
                // the camera button: hand the drag on to what is under the part (a window orbits the camera); a VcoWindow on
                // this same object already does that itself
                _forward = GetComponent<VcoWindow>() == null && transform.parent != null ? transform.parent.gameObject : null;
                if (_forward != null) ExecuteEvents.ExecuteHierarchy(_forward, e, ExecuteEvents.beginDragHandler);
                return;
            }
            var parent = (RectTransform)Target.parent;
            if (RectTransformUtility.ScreenPointToLocalPointInRectangle(parent, e.position, e.pressEventCamera, out var local))
                _offset = Target.anchoredPosition - local;
        }

        public void OnDrag(PointerEventData e)
        {
            if (!_moving)
            {
                if (_forward != null) ExecuteEvents.ExecuteHierarchy(_forward, e, ExecuteEvents.dragHandler);
                return;
            }
            var parent = (RectTransform)Target.parent;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(parent, e.position, e.pressEventCamera, out var local)) return;
            Target.anchoredPosition = local + _offset;
            Clamp(Target);
        }

        public void OnEndDrag(PointerEventData e)
        {
            if (!_moving)
            {
                if (_forward != null) ExecuteEvents.ExecuteHierarchy(_forward, e, ExecuteEvents.endDragHandler);
                _forward = null;
                return;
            }
            _moving = false;
            if (string.IsNullOrEmpty(SaveKey)) return;
            ClientConfig.Current.SetWindowPlace(SaveKey, Target.anchoredPosition);
            ClientConfig.Current.Save();
        }

        /// <summary>Keeps at least 40 px of the part on screen (its parent's rect).</summary>
        public static void Clamp(RectTransform rt)
        {
            var parent = rt.parent as RectTransform;
            if (parent == null) return;
            var corners = new Vector3[4];
            rt.GetWorldCorners(corners);
            var p = new Vector3[4];
            parent.GetWorldCorners(p);
            float scale = parent.lossyScale.x > 0 ? parent.lossyScale.x : 1f;
            const float keep = 40f;
            Vector3 shift = Vector3.zero;
            if (corners[2].x < p[0].x + keep * scale) shift.x = p[0].x + keep * scale - corners[2].x;
            if (corners[0].x > p[2].x - keep * scale) shift.x = p[2].x - keep * scale - corners[0].x;
            if (corners[2].y > p[2].y) shift.y = p[2].y - corners[2].y;               // title edge never above the top
            if (corners[2].y < p[0].y + keep * scale) shift.y = p[0].y + keep * scale - corners[2].y;
            if (shift != Vector3.zero) rt.position += shift;
        }
    }
}

using System;
using OpenVCO.Core;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace OpenVCO.UI
{
    /// <summary>
    /// A whole window as the place to put a picked-up or dragged article: while one is held that the window takes, a sheet
    /// lies over it and says what happens there. The sheet keeps the rows below from being clicked by the same press.
    /// </summary>
    public sealed class ItemDropZone : MonoBehaviour
    {
        Func<ItemSlot, bool> _takes;
        Action<ItemSlot> _put;
        GameObject _sheet;
        Image _shade;
        Text _words;
        Vector2 _putAt;
        bool _spent;

        public static ItemDropZone Cover(RectTransform body, float width, float height, string words, Func<ItemSlot, bool> takes, Action<ItemSlot> put)
        {
            var zone = body.gameObject.AddComponent<ItemDropZone>();
            zone._takes = takes;
            zone._put = put;
            var sheet = UiKit.Node(body, "dropzone", TimberKit.Inner, TimberKit.Inner, width - 2 * TimberKit.Inner, height - 2 * TimberKit.Inner);
            zone._shade = UiKit.Paint(sheet.gameObject, UiStyle.White, new Color(0.05f, 0.03f, 0.02f, 0.82f), true);
            var text = TimberKit.Write(sheet, 20, (height - 2 * TimberKit.Inner) / 2 - 40, width - 2 * TimberKit.Inner - 40, 80, Loc.Tr(words), 20,
                new Color32(255, 220, 110, 255), TextAnchor.MiddleCenter, true, "words");
            text.horizontalOverflow = HorizontalWrapMode.Wrap;
            TimberKit.Outlined(text);
            zone._words = text;
            sheet.gameObject.AddComponent<Sheet>().Zone = zone;
            sheet.gameObject.SetActive(false);
            zone._sheet = sheet.gameObject;
            return zone;
        }

        public bool Takes(ItemSlot source) => source != null && source.HasItem && _takes(source);

        internal void Put(ItemSlot source) => _put(source);

        bool _shown;

        static Vector2 Pointer() => VcoInput.MouseDevice != null ? VcoInput.MouseDevice.position.ReadValue() : Vector2.zero;

        void LateUpdate()
        {
            bool on = Takes(ItemSlot.Dragging);
            if (on == _shown)
            {
                // put down: the clear sheet stays until the pointer moves, or the row under it would lay its description
                // over the question that has just come up
                if (_spent && (Pointer() - _putAt).sqrMagnitude > 64) { _spent = false; _sheet.SetActive(false); }
                return;
            }
            _shown = on;
            _spent = !on;
            _putAt = Pointer();
            _shade.color = new Color(0.05f, 0.03f, 0.02f, on ? 0.82f : 0.001f);
            _words.enabled = on;
            _sheet.SetActive(true);
            _sheet.transform.SetAsLastSibling();
        }

        sealed class Sheet : MonoBehaviour, IPointerClickHandler, IDropHandler
        {
            public ItemDropZone Zone;

            public void OnPointerClick(PointerEventData e)
            {
                if (e.button == PointerEventData.InputButton.Left && !e.dragging) ItemSlot.PutHeld(Zone);
            }

            public void OnDrop(PointerEventData e)
            {
                // drag-and-drop option; the sticky drag ends in ItemSlot.OnEndDrag
                if (!ItemSlot.Sticky && Zone.Takes(ItemSlot.Dragging)) Zone.Put(ItemSlot.Dragging);
            }
        }
    }
}

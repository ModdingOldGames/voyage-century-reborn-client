using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace OpenVCO.UI
{
    /// <summary>[Information] popup (DlgSystemMessage.xml at 363,568): navy box with the item icon and the orange line,
    /// shown a few seconds; the same line is echoed in the chat in orange.</summary>
    public sealed class InformationPopup : UiPanel
    {
        Text _text;
        float _until;

        protected override VcoWindow Build()
        {
            var w = OpenXml("dlgSystemMessage");
            if (w == null) return null;
            w.Draggable = false;
            var list = w.Find("mlbInfo");
            if (list != null)
            {
                foreach (Transform c in list) c.gameObject.SetActive(false);
                _text = UiKit.Label(list, 0, 0, list.rect.width, list.rect.height, "", 12, new Color32(255, 140, 60, 255), TextAnchor.MiddleLeft, "text", true);
            }
            foreach (var g in w.GetComponentsInChildren<Graphic>(true)) g.raycastTarget = false;
            return w;
        }

        public void Push(string text)
        {
            Show();
            if (_text != null) _text.text = (text ?? "").Replace("[Information]", "").Trim().Replace("<", "\u2039").Replace(">", "\u203a");
            _until = Time.unscaledTime + 5f;
        }

        public override void Tick()
        {
            if (Time.unscaledTime > _until) Hide();
        }
    }

    /// <summary>System Broadcast (DlgSystemInfo.xml at 363,0): parchment with a red close button and an "n/m" pager,
    /// e.g. the client's chat flood-control warning.</summary>
    public sealed class SystemBroadcast : UiPanel
    {
        readonly List<string> _pages = new List<string>();
        int _index;
        Text _text;
        VcoWindow _w;

        protected override VcoWindow Build()
        {
            _w = OpenXml("dlgSystemInfo");
            if (_w == null) return null;
            // movable (it opened over the middle of the screen with no way to push it aside); kept where it was left
            _w.Draggable = false;
            UiDragHandle.Attach(_w.gameObject, (RectTransform)_w.transform, "dlgSystemInfo");
            var list = _w.Find("mlbInfo");
            if (list != null) _text = UiKit.Label(list, 0, 0, list.rect.width, list.rect.height, "", 12, new Color32(60, 30, 10, 255), TextAnchor.UpperLeft, "text", true);
            if (_text != null) Object.Destroy(_text.GetComponent<Shadow>());
            _w.On("btnOk", Hide);
            _w.On("btnPre", () => { _index = Mathf.Max(0, _index - 1); Refresh(); });
            _w.On("btnNext", () => { _index = Mathf.Min(_pages.Count - 1, _index + 1); Refresh(); });
            return _w;
        }

        public void Push(string text)
        {
            _pages.Add(text ?? "");
            _index = _pages.Count - 1;
            Show();
            Refresh();
        }

        public override void Refresh()
        {
            if (_w == null || _pages.Count == 0) return;
            if (_text != null) _text.text = _pages[_index].Replace("<", "\u2039").Replace(">", "\u203a");
            _w.SetText("lbtext", (_index + 1) + "/" + _pages.Count);
        }
    }
}

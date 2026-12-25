using OpenVCO.CameraRig;
using OpenVCO.Game;
using UnityEngine;

namespace OpenVCO.UI
{
    /// <summary>
    /// While the player talks to someone in OpenVCO's conversation window, or stands in the shop, bank or store opened from it:
    /// who that is and which part of the screen the window leaves free. The camera shows the two people there
    /// (<see cref="OrbitCamera.TalkWith"/>), the centre messages move there, and the target portrait at the top stays away.
    /// </summary>
    public static class TalkStage
    {
        /// <summary>The one the player deals with, 0 = nobody.</summary>
        public static int Partner { get; private set; }
        public static bool On => Partner != 0;
        /// <summary>The free part of the screen's width, 0..1.</summary>
        public static float Left { get; private set; }
        public static float Right { get; private set; } = 1f;
        public static float Middle => (Left + Right) / 2f;

        static readonly Vector3[] Corners = new Vector3[4];

        /// <summary>Once per frame, from the HUD.</summary>
        public static void Tick(GameUi ui)
        {
            int partner = 0;
            RectTransform window = null;
            if (NpcDialogPanel.New)
            {
                var talk = ui.Panel<NpcDialogPanel>();
                if (talk.IsOpen && talk.Window != null) { partner = talk.NpcId; window = (RectTransform)talk.Window.transform; }
                else foreach (var p in ui.Panels)
                    if (p.IsOpen && p.Window != null && p.MenuNpc != 0) { partner = p.MenuNpc; window = p is ShopPanel shop ? shop.ShopFrame : (RectTransform)p.Window.transform; break; }
            }
            Partner = partner;
            Left = 0f;
            Right = 1f;
            var other = partner != 0 && WorldController.Instance != null ? WorldController.Instance.ViewOf(partner) : null;
            if (window != null && Screen.width > 0)
            {
                var canvas = window.GetComponentInParent<Canvas>();
                var cam = canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay ? canvas.worldCamera : null;
                window.GetWorldCorners(Corners);
                float left = RectTransformUtility.WorldToScreenPoint(cam, Corners[0]).x / Screen.width, right = RectTransformUtility.WorldToScreenPoint(cam, Corners[2]).x / Screen.width;
                // the wider side of the window; too narrow a one is no stage
                if (1f - right >= left && 1f - right > 0.2f) Left = Mathf.Clamp01(right);
                else if (left > 0.2f) Right = Mathf.Clamp01(left);
            }
            OrbitCamera.TalkWith = other != null ? other.transform : null;
            OrbitCamera.TalkAt = Mathf.Clamp(Middle * 2f - 1f, -0.6f, 0.6f);
        }
    }
}

using UnityEngine;

namespace OpenVCO.UI
{
    /// <summary>Debug helper: opens the listed windows on Start (e.g. "login", "hud", "dlgRoleGoods") and logs clicks.</summary>
    public sealed class VcoUiAutoOpen : MonoBehaviour
    {
        public string[] Windows = { "hud" };
        public bool LogClicks = true;

        void Start()
        {
            if (LogClicks) VcoUi.Clicked += (window, control) => Debug.Log("[OpenVCO.UI] click " + window.WindowName + "/" + control);
            foreach (var name in Windows)
                if (!string.IsNullOrEmpty(name)) VcoUi.Open(name);
        }
    }
}
